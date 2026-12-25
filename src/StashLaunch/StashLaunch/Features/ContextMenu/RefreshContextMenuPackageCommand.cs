using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// アプリの更新で右クリックメニューの登録が古くなっていれば、登録し直す要求。
/// </summary>
public sealed record RefreshContextMenuPackageCommand : ICommand<Unit>;

/// <summary>
/// <see cref="RefreshContextMenuPackageCommand"/> を処理する。
/// </summary>
/// <param name="package">右クリックメニューのパッケージ。</param>
/// <param name="logger">ログの出力先。</param>
/// <param name="timeout">Windows の登録を待つ長さ。</param>
/// <param name="isPackaged">本体がパッケージの環境で動いているかを返す処理。</param>
public sealed class RefreshContextMenuPackageCommandHandler(
    ContextMenuPackage package,
    ILogger<RefreshContextMenuPackageCommandHandler> logger,
    TimeSpan timeout,
    Func<bool> isPackaged)
    : ICommandHandler<RefreshContextMenuPackageCommand, Unit>
{
    /// <summary>
    /// 実際の環境の判定で初期化する。
    /// </summary>
    /// <param name="package">右クリックメニューのパッケージ。</param>
    /// <param name="logger">ログの出力先。</param>
    public RefreshContextMenuPackageCommandHandler(ContextMenuPackage package, ILogger<RefreshContextMenuPackageCommandHandler> logger)
        : this(package, logger, SetContextMenuEnabledCommandHandler.DefaultTimeout, Shared.Interop.Kernel32.HasPackageIdentity)
    {
    }

    /// <summary>
    /// 古くなっていれば登録し直す。隠しているときは、次に出すときに登録するので何もしない。
    /// </summary>
    /// <returns>処理の完了。</returns>
    public async ValueTask<Unit> HandleAsync(RefreshContextMenuPackageCommand command, CancellationToken cancellationToken)
    {
        if (isPackaged() || package.IsHidden() || package.FindMissingFiles().Count > 0)
            return Unit.Default;

        // 登録の一覧を読むのにも、登録し直すのにも時間がかかるので、UI スレッドでは行わない。
        // Windows の処理が戻らないことがあるので、呼び出し元が先へ進めるよう、待つ長さを限る
        var refresh = Task.Run(async () =>
        {
            if (!package.IsOutdated())
                return;

            await package.RegisterAsync(cancellationToken);
            if (package.IsOutdated())
                logger.LogWarning("右クリックメニューの登録を直しきれませんでした。次の起動でもう一度試します。");
            else
                logger.LogInformation("右クリックメニューの登録が今の本体や Windows の設定と合っていなかったので、登録し直しました。");
        }, cancellationToken);
        try
        {
            await refresh.WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            // 登録そのものは済んでいることがある。項目が二重に出たままにしない
            if (!await Task.Run(package.SettleRegistration, cancellationToken).WaitAsync(timeout, cancellationToken))
                throw;
            logger.LogWarning("右クリックメニューの登録し直しが {Seconds} 秒で終わりませんでしたが、項目は出ています。", timeout.TotalSeconds);
        }

        return Unit.Default;
    }
}
