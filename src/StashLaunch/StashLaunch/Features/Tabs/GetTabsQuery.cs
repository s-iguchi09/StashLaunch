using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// 利用者が作ったタブを並び順に取得する要求。
/// </summary>
public sealed record GetTabsQuery : IQuery<IReadOnlyList<StashTab>>;

/// <summary>
/// <see cref="GetTabsQuery"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class GetTabsQueryHandler(StashDatabase database) : IQueryHandler<GetTabsQuery, IReadOnlyList<StashTab>>
{
    /// <summary>
    /// タブを読む。
    /// </summary>
    public ValueTask<IReadOnlyList<StashTab>> HandleAsync(GetTabsQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(Load, cancellationToken));

    /// <summary>
    /// タブを読む。別のスレッドで動く。
    /// </summary>
    /// <returns>並び順のタブ。</returns>
    private IReadOnlyList<StashTab> Load()
    {
        using var connection = database.Open();
        return TabRows.LoadAll(connection, null);
    }
}
