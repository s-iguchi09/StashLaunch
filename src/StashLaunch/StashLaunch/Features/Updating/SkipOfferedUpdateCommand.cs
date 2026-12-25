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
/// <param name="updater">取得しておいた版を消すもの。</param>
/// <param name="offer">利用者に選んでもらっている版。</param>
/// <param name="mediator">設定の保存の送り先。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class SkipOfferedUpdateCommandHandler(
    IAppUpdater updater,
    UpdateOffer offer,
    IMediator mediator,
    ILogger<SkipOfferedUpdateCommandHandler> logger) : ICommandHandler<SkipOfferedUpdateCommand, bool>
{
    /// <summary>
    /// 飛ばす版を設定に書き、選んでもらう版を無しにする。
    /// </summary>
    /// <returns>設定に書けたら <see langword="true"/>。書けなければ、次の起動でまた知らせる。</returns>
    public async ValueTask<bool> HandleAsync(SkipOfferedUpdateCommand command, CancellationToken cancellationToken)
    {
        if (offer.Current.Value is not { } update)
            return true;

        // 前に「今すぐ更新」を選び、入れ替えだけに失敗していると、取得した版が残っている
        updater.Discard(update);
        var version = update.Version.ToString();
        var saved = await mediator.SendAsync(new SaveSettingsCommand(settings => settings with { SkippedVersion = version }), cancellationToken);
        logger.LogInformation("新しい版 {Version} を飛ばします。設定の保存: {Saved}", version, saved);
        offer.Current.Value = null;
        return saved;
    }
}
