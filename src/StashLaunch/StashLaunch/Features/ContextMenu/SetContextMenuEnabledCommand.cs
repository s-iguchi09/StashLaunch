using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// エクスプローラーの右クリックメニューに「StashLaunch に追加」を出すか、外す要求。
/// </summary>
/// <param name="Enabled">出すなら <see langword="true"/>、外すなら <see langword="false"/>。</param>
public sealed record SetContextMenuEnabledCommand(bool Enabled) : ICommand<ContextMenuChangeResult>;

/// <summary>
/// 右クリックメニューを出したり外したりした結果。
/// </summary>
/// <param name="Succeeded">できたかどうか。</param>
/// <param name="Reason">できなかった理由(利用者に見せる文)。できたときは空。</param>
public sealed record ContextMenuChangeResult(bool Succeeded, string Reason);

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
        // パッケージの環境で動いている本体が自分のパッケージを外すと、Windows に止められる
        if (isPackaged())
        {
            logger.LogWarning("パッケージの環境で動いているため、右クリックメニューを切り替えません。");
            return new(false, "StashLaunch を終了し、スタートメニューなどから起動し直してから、もう一度選んでください。");
        }

        if (command.Enabled)
        {
            var missing = package.FindMissingFiles();
            if (missing.Count > 0)
            {
                logger.LogWarning("右クリックメニューに要るファイルがありません。{Files}", string.Join(", ", missing));
                return new(false, $"右クリックメニューに要るファイル({string.Join("、", missing)})がありません。");
            }
        }

        try
        {
            logger.LogInformation(command.Enabled ? "右クリックメニューに項目を出します。" : "右クリックメニューから項目を外します。");
            var change = command.Enabled
                ? Task.Run(() => package.RegisterAsync(cancellationToken), cancellationToken)
                : Task.Run(() => package.UnregisterAsync(cancellationToken), cancellationToken);
            try
            {
                await change.WaitAsync(timeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                // Windows の処理が戻らなくても、登録や解除そのものは済んでいることがある。実際の状態で決める
                if (package.IsRegistered() != command.Enabled)
                    throw;
                logger.LogWarning("右クリックメニューの切り替えが {Seconds} 秒で終わりませんでしたが、切り替わっていました。", timeout.TotalSeconds);
            }

            logger.LogInformation(command.Enabled ? "右クリックメニューに項目を出しました。" : "右クリックメニューから項目を外しました。");
            return new(true, string.Empty);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 開発者モードが無効なときなど。Windows の理由はログに残す
            logger.LogWarning(ex, command.Enabled ? "右クリックメニューに項目を出せませんでした。" : "右クリックメニューから項目を外せませんでした。");
            return new(false, command.Enabled
                ? "Windows に登録できませんでした。今は開発者モードが必要です。詳しくはログを確かめてください。"
                : "Windows から外せませんでした。詳しくはログを確かめてください。");
        }
    }
}
