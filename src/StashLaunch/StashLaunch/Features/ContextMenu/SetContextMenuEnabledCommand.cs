using System.IO;
using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// エクスプローラーの右クリックメニューに「StashLaunch に追加」を出すか、外す要求。
/// </summary>
/// <param name="Enabled">出すなら <see langword="true"/>、外すなら <see langword="false"/>。外すときはパッケージの登録を残し、項目を隠す。</param>
public sealed record SetContextMenuEnabledCommand(bool Enabled) : ICommand<ContextMenuChangeResult>;

/// <summary>
/// 右クリックメニューを出したり外したりした結果。
/// </summary>
/// <param name="Succeeded">できたかどうか。</param>
/// <param name="Reason">できなかった理由(利用者に見せる文)。できたときは空。</param>
/// <param name="IsClassicOnly">出した項目が、「その他のオプションを確認」の中だけに出るかどうか。</param>
public sealed record ContextMenuChangeResult(bool Succeeded, string Reason, bool IsClassicOnly = false);

/// <summary>
/// <see cref="SetContextMenuEnabledCommand"/> を処理する。
/// </summary>
/// <param name="package">右クリックメニューのパッケージ。</param>
/// <param name="logger">ログの出力先。</param>
/// <param name="timeout">Windows の登録や解除を待つ長さ。</param>
/// <param name="isPackaged">本体がパッケージの環境で動いているかを返す処理。</param>
public sealed class SetContextMenuEnabledCommandHandler(
    ContextMenuPackage package,
    ILogger<SetContextMenuEnabledCommandHandler> logger,
    TimeSpan timeout,
    Func<bool> isPackaged)
    : ICommandHandler<SetContextMenuEnabledCommand, ContextMenuChangeResult>
{
    /// <summary>Windows の登録や解除を待つ長さの既定値。</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 既定の待つ長さと、実際の環境の判定で初期化する。
    /// </summary>
    /// <param name="package">右クリックメニューのパッケージ。</param>
    /// <param name="logger">ログの出力先。</param>
    public SetContextMenuEnabledCommandHandler(ContextMenuPackage package, ILogger<SetContextMenuEnabledCommandHandler> logger)
        : this(package, logger, DefaultTimeout, Shared.Interop.Kernel32.HasPackageIdentity)
    {
    }

    /// <summary>
    /// パッケージを登録するか、外す。
    /// </summary>
    /// <returns>結果。</returns>
    public async ValueTask<ContextMenuChangeResult> HandleAsync(SetContextMenuEnabledCommand command, CancellationToken cancellationToken)
    {
        // パッケージの環境で動いている本体は、レジストリへの書き込みが別の場所へ移され、パッケージの操作も Windows に止められることがある
        if (isPackaged())
        {
            logger.LogWarning("パッケージの環境で動いているため、右クリックメニューを切り替えません。");
            return new(false, "StashLaunch を終了し、スタートメニューなどから起動し直してから、もう一度選んでください。");
        }

        // 外すときは、登録は残して隠すだけにする(登録と削除には数秒かかるため)
        try
        {
            if (!command.Enabled)
            {
                package.SetHidden(true);
                logger.LogInformation("右クリックメニューの項目を隠しました。");
                return new(true, string.Empty);
            }

            // このフォルダの今の版で登録済みなら、隠すのをやめるだけで出る
            if (await Task.Run(IsUpToDate, cancellationToken))
            {
                package.SetHidden(false);
                logger.LogInformation("右クリックメニューの項目を出しました(登録済み)。");
                return new(true, string.Empty, await IsClassicOnlyAsync(cancellationToken));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or System.Runtime.InteropServices.COMException)
        {
            logger.LogWarning(ex, "右クリックメニューの設定を書き込めませんでした。");
            return new(false, "設定を書き込めませんでした。詳しくはログを確かめてください。");
        }

        var missing = package.FindMissingFiles();
        if (missing.Count > 0)
        {
            logger.LogWarning("右クリックメニューに要るファイルがありません。{Files}", string.Join(", ", missing));
            return new(false, $"右クリックメニューに要るファイル({string.Join("、", missing)})がありません。");
        }

        try
        {
            logger.LogInformation("右クリックメニューに項目を出すため、Windows に登録します。");
            var change = Task.Run(() => package.RegisterAsync(cancellationToken), cancellationToken);
            try
            {
                await change.WaitAsync(timeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                // Windows の処理が戻らなくても、登録や解除そのものは済んでいることがある。実際の状態で決める
                if (!await Task.Run(package.SettleRegistration, cancellationToken).WaitAsync(timeout, cancellationToken))
                    throw;
                logger.LogWarning("右クリックメニューの切り替えが {Seconds} 秒で終わりませんでしたが、項目は出ています。残りの切り替えがあれば、次の起動で行います。", timeout.TotalSeconds);
            }

            package.SetHidden(false);
            logger.LogInformation("右クリックメニューに項目を出しました。");
            return new(true, string.Empty, await IsClassicOnlyAsync(cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Windows の理由はログに残す
            logger.LogWarning(ex, "右クリックメニューに項目を出せませんでした。");
            return new(false, "Windows に登録できませんでした。詳しくはログを確かめてください。");
        }
    }

    /// <summary>
    /// 項目が従来のメニューだけに出るかを、UI スレッドの外で調べる。項目はもう出ているので、調べられなくても失敗とはしない。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>従来のメニューだけに出るなら <see langword="true"/>。調べられなければ <see langword="false"/>。</returns>
    private async Task<bool> IsClassicOnlyAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(package.IsClassicOnly, cancellationToken).WaitAsync(timeout, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "右クリックメニューの項目が出る場所を調べられませんでした。");
            return false;
        }
    }

    /// <summary>
    /// このフォルダの今の版で登録しているかを調べる。隠している間にアプリが更新されると、前の版の登録が残っている。
    /// </summary>
    /// <returns>登録していれば <see langword="true"/>。</returns>
    private bool IsUpToDate() => package.IsRegistered() && !package.IsOutdated();
}
