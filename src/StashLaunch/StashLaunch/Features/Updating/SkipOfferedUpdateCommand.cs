using Microsoft.Extensions.Logging;
using StashLaunch.Features.Settings;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 選んでもらっている新しい版を飛ばす要求。もっと新しい版が出るまで、知らせなくなる。
/// </summary>
public sealed record SkipOfferedUpdateCommand : ICommand<bool>;

/// <summary>
/// <see cref="SkipOfferedUpdateCommand"/> を処理する。
/// </summary>
/// <param name="offer">利用者に選んでもらっている版。</param>
/// <param name="mediator">設定の保存の送り先。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class SkipOfferedUpdateCommandHandler(
    UpdateOffer offer,
    IMediator mediator,
    ILogger<SkipOfferedUpdateCommandHandler> logger) : ICommandHandler<SkipOfferedUpdateCommand, bool>
{
    /// <summary>
    /// 飛ばす版を設定に書き、選んでもらう版をなしにする。書けなければ、もう一度選べるよう残す。
    /// </summary>
    /// <returns>設定に書けたら <see langword="true"/>。書けなければ <see langword="false"/>。</returns>
    public async ValueTask<bool> HandleAsync(SkipOfferedUpdateCommand command, CancellationToken cancellationToken)
    {
        if (offer.Current.Value is not { } update)
            return true;

        var version = update.Version.ToString();
        // 前に更新を選び、入れ替えだけに失敗していると、ダウンロードした版が残っている。選んだことも取り消し、次の起動で入れ替えない
        var saved = await mediator.SendAsync(new SaveSettingsCommand(settings => settings with { SkippedVersion = version, ApprovedVersion = null }), cancellationToken);
        logger.LogInformation("新しい版 {Version} を飛ばします。設定の保存: {Saved}", version, saved);
        if (saved)
            offer.Current.Value = null;
        return saved;
    }
}
