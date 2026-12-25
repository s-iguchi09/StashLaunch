using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 新しい版を確かめ、修正だけの版なら裏で取得しておき、それ以外なら利用者に選んでもらう要求。
/// </summary>
public sealed record PrepareUpdateCommand : ICommand<Unit>;

/// <summary>
/// <see cref="PrepareUpdateCommand"/> を処理する。
/// </summary>
/// <param name="updater">新しい版を探し、取得するもの。</param>
/// <param name="settings">設定。</param>
/// <param name="offer">利用者に選んでもらう版の置き場所。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class PrepareUpdateCommandHandler(
    IAppUpdater updater,
    SettingsStore settings,
    UpdateOffer offer,
    ILogger<PrepareUpdateCommandHandler> logger) : ICommandHandler<PrepareUpdateCommand, Unit>
{
    /// <summary>
    /// 新しい版を確かめる。3桁目だけが上がった版は取得しておき、次に起動したときに入れ替える。
    /// 1桁目か2桁目が上がった版は、飛ばすことにした版でなければ、更新のしかたを選んでもらう。
    /// </summary>
    /// <returns>処理の完了。</returns>
    public async ValueTask<Unit> HandleAsync(PrepareUpdateCommand command, CancellationToken cancellationToken)
    {
        // 自動更新を切っている人の PC からは、確かめる通信もしない
        if (!settings.Current.AutoUpdate || updater.CurrentVersion is not { } current)
            return Unit.Default;

        // 確かめる通信は途中でやめられないので、終了を待たせないよう、待つのをやめる
        if (await updater.FindAsync().WaitAsync(cancellationToken) is not { } update)
        {
            logger.LogInformation("新しい版はありません。今の版: {Current}", current);
            return Unit.Default;
        }

        // 確かめている間に、自動更新を切られていることがある
        if (!settings.Current.AutoUpdate)
            return Unit.Default;

        if (!IsFixOnly(current, update.Version))
        {
            var isSkipped = settings.Current.SkippedVersion == update.Version.ToString();
            logger.LogInformation("新しい版 {Version} があります。今の版: {Current} 飛ばす版: {IsSkipped}", update.Version, current, isSkipped);
            if (!isSkipped)
                offer.Current.Value = update;
            return Unit.Default;
        }

        await updater.DownloadAsync(update, cancellationToken);
        logger.LogInformation("新しい版 {Version} を取得しました。次に起動したときに入れ替えます。今の版: {Current}", update.Version, current);
        return Unit.Default;
    }

    /// <summary>
    /// 修正だけの版(1桁目と2桁目が同じ版)かを調べる。
    /// </summary>
    /// <param name="current">今の版。</param>
    /// <param name="next">新しい版。</param>
    /// <returns>修正だけの版なら <see langword="true"/>。</returns>
    private static bool IsFixOnly(Version current, Version next) =>
        next.Major == current.Major && next.Minor == current.Minor;
}
