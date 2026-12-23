using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.AutoTabs;

/// <summary>
/// 「履歴」タブの項目を取得する要求。最後に起動したのが新しい順に、同じ対象は 1 件にして並べる。
/// </summary>
/// <param name="Count">並べる数の上限。</param>
public sealed record GetRecentItemsQuery(int Count) : IQuery<IReadOnlyList<AutoTabItem>>;

/// <summary>
/// <see cref="GetRecentItemsQuery"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="index">検索の索引。</param>
/// <param name="time">現在の日時。</param>
public sealed class GetRecentItemsQueryHandler(StashDatabase database, AppIndex index, TimeProvider time)
    : IQueryHandler<GetRecentItemsQuery, IReadOnlyList<AutoTabItem>>
{
    /// <summary>
    /// 項目を並べる。
    /// </summary>
    public ValueTask<IReadOnlyList<AutoTabItem>> HandleAsync(GetRecentItemsQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(() => Load(query.Count), cancellationToken));

    /// <summary>
    /// 項目を並べる。別のスレッドで動く。
    /// </summary>
    /// <param name="count">並べる数の上限。</param>
    /// <returns>新しい順の項目。</returns>
    private IReadOnlyList<AutoTabItem> Load(int count)
    {
        using var connection = database.Open();
        var catalog = new AutoTabCatalog(connection, index);
        var rows = LaunchLogRows.LoadSucceeded(connection, time.GetUtcNow() - LaunchLogRows.Retention);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<AutoTabItem>();
        for (var i = rows.Count - 1; i >= 0 && items.Count < count; i--)
        {
            var row = rows[i];
            if (seen.Add(AutoTabCatalog.KeyOf(row.Kind ?? AutoTabCatalog.GuessKind(row.Target), row.Target)))
                items.Add(catalog.Resolve(row.Target, row.Kind, row.Name));
        }

        return items;
    }
}
