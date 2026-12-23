using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.AutoTabs;

/// <summary>
/// 「よく使う」タブの項目を取得する要求。起動した回数の多い順に並べ、足りなければスタートメニューのアプリで補う。
/// </summary>
/// <param name="Count">並べる数。</param>
public sealed record GetFrequentItemsQuery(int Count) : IQuery<IReadOnlyList<AutoTabItem>>;

/// <summary>
/// <see cref="GetFrequentItemsQuery"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="index">検索の索引。</param>
/// <param name="time">現在の日時。</param>
public sealed class GetFrequentItemsQueryHandler(StashDatabase database, AppIndex index, TimeProvider time)
    : IQueryHandler<GetFrequentItemsQuery, IReadOnlyList<AutoTabItem>>
{
    /// <summary>
    /// 項目を並べる。
    /// </summary>
    public ValueTask<IReadOnlyList<AutoTabItem>> HandleAsync(GetFrequentItemsQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(() => Load(query.Count), cancellationToken));

    /// <summary>
    /// 項目を並べる。別のスレッドで動く。
    /// </summary>
    /// <param name="count">並べる数。</param>
    /// <returns>回数の多い順の項目。</returns>
    private IReadOnlyList<AutoTabItem> Load(int count)
    {
        using var connection = database.Open();
        var catalog = new AutoTabCatalog(connection, index);

        // 同じ回数なら、最後に起動したのが新しい方を先にする
        var counted = new Dictionary<string, (LaunchLogRow Last, int Count)>(StringComparer.Ordinal);
        foreach (var row in LaunchLogRows.LoadSucceeded(connection, time.GetUtcNow() - LaunchLogRows.Retention))
        {
            var key = AutoTabCatalog.KeyOf(row.Kind ?? AutoTabCatalog.GuessKind(row.Target), row.Target);
            counted[key] = (row, counted.GetValueOrDefault(key).Count + 1);
        }

        var items = counted.Values
            .OrderByDescending(value => value.Count)
            .ThenByDescending(value => value.Last.LaunchedAt, StringComparer.Ordinal)
            .Take(count)
            .Select(value => catalog.Resolve(value.Last.Target, value.Last.Kind, value.Last.Name))
            .ToList();

        // 使い始めで記録が少ない間は、スタートメニューのアプリで埋める
        var seen = items.Select(item => AutoTabCatalog.KeyOf(item.Kind, item.Target)).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in index.EntriesOf(IndexerService.AppsSource))
        {
            if (items.Count >= count)
                break;
            if (seen.Add(AutoTabCatalog.KeyOf(entry.Kind, entry.Target)))
                items.Add(new(entry.Kind, entry.Target, entry.Name, catalog.IsStashed(entry.Kind, entry.Target)));
        }

        return items;
    }
}
