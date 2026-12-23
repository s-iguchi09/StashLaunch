using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 今の設定を読む要求。
/// </summary>
public sealed record GetSettingsQuery : IQuery<AppSettings>;

/// <summary>
/// <see cref="GetSettingsQuery"/> を処理する。
/// </summary>
/// <param name="store">設定の保存先。</param>
public sealed class GetSettingsQueryHandler(SettingsStore store) : IQueryHandler<GetSettingsQuery, AppSettings>
{
    /// <summary>
    /// 今の設定を返す。
    /// </summary>
    public ValueTask<AppSettings> HandleAsync(GetSettingsQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(store.Current);
}
