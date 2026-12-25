using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 利用者が選んだ新しい版を取得する要求。
/// </summary>
/// <param name="AppliesAfterExit">
/// アプリを終了したらすぐに入れ替えて起動し直すかどうか。<see langword="false"/> なら、次に起動したときに入れ替える。
/// </param>
public sealed record DownloadOfferedUpdateCommand(bool AppliesAfterExit) : ICommand<Unit>;

/// <summary>
/// <see cref="DownloadOfferedUpdateCommand"/> を処理する。
/// </summary>
/// <param name="updater">新しい版を取得するもの。</param>
/// <param name="offer">利用者に選んでもらっている版。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class DownloadOfferedUpdateCommandHandler(
    IAppUpdater updater,
    UpdateOffer offer,
    ILogger<DownloadOfferedUpdateCommandHandler> logger) : ICommandHandler<DownloadOfferedUpdateCommand, Unit>
{
    /// <summary>
    /// 新しい版を取得する。終えたら、選んでもらう版を無しにする。失敗したら、もう一度選べるよう残す。
    /// </summary>
    /// <returns>処理の完了。</returns>
    /// <exception cref="InvalidOperationException">選んでもらっている版が無いとき。</exception>
    public async ValueTask<Unit> HandleAsync(DownloadOfferedUpdateCommand command, CancellationToken cancellationToken)
    {
        var update = offer.Current.Value ?? throw new InvalidOperationException("取得する新しい版がありません。");
        await updater.DownloadAsync(update, cancellationToken);
        logger.LogInformation("利用者が選んだ版 {Version} を取得しました。", update.Version);
        if (command.AppliesAfterExit)
            updater.ApplyAfterExit(update);

        offer.Current.Value = null;
        return Unit.Default;
    }
}
