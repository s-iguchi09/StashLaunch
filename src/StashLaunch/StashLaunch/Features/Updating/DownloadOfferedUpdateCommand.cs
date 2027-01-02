using Microsoft.Extensions.Logging;
using StashLaunch.Features.Settings;
using StashLaunch.Shared.Mediator;
using System.IO;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 利用者が選んだ新しい版をダウンロードする要求。
/// </summary>
/// <param name="AppliesAfterExit">
/// アプリを終了したらすぐに入れ替えて起動し直すかどうか。<see langword="false"/> なら、次に起動したときに入れ替える。
/// </param>
public sealed record DownloadOfferedUpdateCommand(bool AppliesAfterExit) : ICommand<bool>;

/// <summary>
/// <see cref="DownloadOfferedUpdateCommand"/> を処理する。
/// </summary>
/// <param name="updater">新しい版をダウンロードするもの。</param>
/// <param name="offer">利用者に選んでもらっている版。</param>
/// <param name="mediator">設定の保存の送り先。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class DownloadOfferedUpdateCommandHandler(
    IAppUpdater updater,
    UpdateOffer offer,
    IMediator mediator,
    ILogger<DownloadOfferedUpdateCommandHandler> logger) : ICommandHandler<DownloadOfferedUpdateCommand, bool>
{
    /// <summary>
    /// 新しい版をダウンロードする。次に起動したときに入れ替えるなら、選んだ版を設定に書く。
    /// 終えたら、選んでもらう版をなしにする。失敗したら、もう一度選べるよう残す。
    /// </summary>
    /// <returns>ダウンロードしたら <see langword="true"/>。ダウンロードしている間に自動の更新を切られ、取り消したら <see langword="false"/>。</returns>
    /// <exception cref="InvalidOperationException">選んでもらっている版がないとき。</exception>
    /// <exception cref="IOException">選んだ版を設定に書けなかったとき。</exception>
    public async ValueTask<bool> HandleAsync(DownloadOfferedUpdateCommand command, CancellationToken cancellationToken)
    {
        var update = offer.Current.Value ?? throw new InvalidOperationException("ダウンロードする新しい版がありません。");
        await updater.DownloadAsync(update, cancellationToken);
        if (IsCanceled(update))
            return false;

        logger.LogInformation("利用者が選んだ版 {Version} をダウンロードしました。", update.Version);
        if (command.AppliesAfterExit)
        {
            updater.ApplyAfterExit(update);
        }
        else
        {
            var version = update.Version.ToString();
            if (!await mediator.SendAsync(new SaveSettingsCommand(settings => settings with { ApprovedVersion = version }), cancellationToken))
                throw new IOException("次に起動したときに更新することを、設定に書けませんでした。");

            // 設定のファイルを手で書き換えて自動の更新を切っていると、保存したときに初めてわかり、選んだことは残らない
            if (IsCanceled(update))
                return false;
        }

        offer.Current.Value = null;
        return true;
    }

    /// <summary>
    /// 自動の更新を切られ、更新を取り消されたかを調べる。
    /// </summary>
    /// <param name="update">更新する版。</param>
    /// <returns>取り消されていれば <see langword="true"/>。</returns>
    private bool IsCanceled(AvailableUpdate update)
    {
        if (offer.Current.Value == update)
            return false;

        logger.LogInformation("自動の更新を切られたので、版 {Version} には更新しません。", update.Version);
        return true;
    }
}
