using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.IO;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索の候補の一覧を作る要求。索引、Stash の項目、起動の回数をまとめる。
/// </summary>
public sealed record GetSearchContextQuery : IQuery<SearchContext>;

/// <summary>
/// <see cref="GetSearchContextQuery"/> を処理する。
/// </summary>
/// <param name="index">検索の索引。</param>
/// <param name="database">データベース。</param>
public sealed class GetSearchContextQueryHandler(AppIndex index, StashDatabase database) : IQueryHandler<GetSearchContextQuery, SearchContext>
{
    /// <summary>
    /// 候補の一覧を作る。データベースを読み、名前をそろえるので、別のスレッドで行う。
    /// </summary>
    /// <returns>候補の一覧。</returns>
    public ValueTask<SearchContext> HandleAsync(GetSearchContextQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(() => Build(cancellationToken), cancellationToken));

    /// <summary>
    /// 候補の一覧を作る。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>候補の一覧。</returns>
    private SearchContext Build(CancellationToken cancellationToken)
    {
        var stashed = new List<StashItem>();
        var isComplete = true;
        // URL は大文字と小文字を区別し、ファイルとアプリは区別せずに合算する(StashTarget.IsSame と同じ扱い)
        var exactCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var foldedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var connection = database.Open();
            stashed = StashItemRows.LoadTab(connection, null, StashDatabase.DefaultTabId);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT target, COUNT(*) FROM launch_log WHERE succeeded = 1 GROUP BY target;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var target = reader.GetString(0);
                var count = reader.GetInt32(1);
                exactCounts[target] = count;
                foldedCounts[target] = foldedCounts.GetValueOrDefault(target) + count;
            }
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // データベースを開けなくても、アプリやファイルは検索できるようにする
            isComplete = false;
        }

        var candidates = new List<SearchCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int CountOf(StashItemKind kind, string target) =>
            kind == StashItemKind.Url ? exactCounts.GetValueOrDefault(target) : foldedCounts.GetValueOrDefault(target);

        // Stash の項目を先に入れ、索引の同じ対象は「登録している」印だけにする
        foreach (var item in stashed)
        {
            var detail = item.Kind switch
            {
                StashItemKind.Url => item.Target,
                StashItemKind.App => "アプリ",
                _ => Path.GetDirectoryName(item.Target) ?? string.Empty,
            };
            var entry = new IndexEntry(item.Kind, item.Target, item.DisplayName, detail);
            seen.Add(SameTargetKey(item.Kind, item.Target));
            candidates.Add(new(entry, SearchScorer.Normalize(item.DisplayName), true, CountOf(item.Kind, item.Target)));
        }

        foreach (var entry in index.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (seen.Add(SameTargetKey(entry.Kind, entry.Target)))
                candidates.Add(new(entry, SearchScorer.Normalize(entry.Name), false, CountOf(entry.Kind, entry.Target)));
        }

        return new(candidates, isComplete);
    }

    /// <summary>
    /// 同じ対象かを見分ける鍵。URL は大文字と小文字を区別し、ほかは区別しない。
    /// </summary>
    /// <param name="kind">項目の種類。</param>
    /// <param name="target">対象。</param>
    /// <returns>鍵。</returns>
    private static string SameTargetKey(StashItemKind kind, string target) =>
        kind == StashItemKind.Url ? "url:" + target : "path:" + target.ToUpperInvariant();
}
