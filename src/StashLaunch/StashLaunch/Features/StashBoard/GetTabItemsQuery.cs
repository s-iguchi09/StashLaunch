using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// タブの項目を並び順に取得する要求。
/// </summary>
/// <param name="TabId">タブの ID。</param>
public sealed record GetTabItemsQuery(long TabId) : IQuery<IReadOnlyList<StashItem>>;

/// <summary>
/// <see cref="GetTabItemsQuery"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class GetTabItemsQueryHandler(StashDatabase database) : IQueryHandler<GetTabItemsQuery, IReadOnlyList<StashItem>>
{
    /// <summary>
    /// タブの項目を読む。
    /// </summary>
    public ValueTask<IReadOnlyList<StashItem>> HandleAsync(GetTabItemsQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(() => Load(query.TabId), cancellationToken));

    /// <summary>
    /// タブの項目を読む。別のスレッドで動く。
    /// </summary>
    /// <param name="tabId">タブの ID。</param>
    /// <returns>並び順の項目。</returns>
    private IReadOnlyList<StashItem> Load(long tabId)
    {
        using var connection = database.Open();
        return StashItemRows.LoadTab(connection, null, tabId);
    }
}
