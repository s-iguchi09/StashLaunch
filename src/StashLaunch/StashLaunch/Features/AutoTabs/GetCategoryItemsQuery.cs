using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.AutoTabs;

/// <summary>
/// 「カテゴリ」タブの項目を取得する要求。登録した項目と、スタートメニュー、デスクトップの項目を、種類ごとに名前の順で並べる。
/// </summary>
/// <remarks>
/// 指定のフォルダの索引は数万件になることがあるので含めない。
/// </remarks>
public sealed record GetCategoryItemsQuery : IQuery<IReadOnlyList<AutoTabItem>>;

/// <summary>
/// <see cref="GetCategoryItemsQuery"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="index">検索の索引。</param>
public sealed class GetCategoryItemsQueryHandler(StashDatabase database, AppIndex index)
    : IQueryHandler<GetCategoryItemsQuery, IReadOnlyList<AutoTabItem>>
{
    /// <summary>見出しを並べる順。</summary>
    private static readonly (StashItemKind Kind, string Title)[] Groups =
    [
        (StashItemKind.App, "アプリ"),
        (StashItemKind.Folder, "フォルダ"),
        (StashItemKind.File, "ファイル"),
        (StashItemKind.Url, "URL"),
    ];

    /// <summary>
    /// 項目を並べる。
    /// </summary>
    public ValueTask<IReadOnlyList<AutoTabItem>> HandleAsync(GetCategoryItemsQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(Load, cancellationToken));

    /// <summary>
    /// 項目を並べる。別のスレッドで動く。
    /// </summary>
    /// <returns>種類ごと、名前の順の項目。</returns>
    private IReadOnlyList<AutoTabItem> Load()
    {
        using var connection = database.Open();
        var catalog = new AutoTabCatalog(connection, index);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var all = new List<AutoTabItem>();
        foreach (var item in catalog.Stashed)
        {
            if (seen.Add(AutoTabCatalog.KeyOf(item.Kind, item.Target)))
                all.Add(new(item.Kind, item.Target, item.DisplayName, true));
        }

        foreach (var entry in index.EntriesOf(IndexerService.AppsSource).Concat(index.EntriesOf(IndexerService.DesktopSource)))
        {
            if (seen.Add(AutoTabCatalog.KeyOf(entry.Kind, entry.Target)))
                all.Add(new(entry.Kind, entry.Target, entry.Name, false));
        }

        var comparer = StringComparer.Create(System.Globalization.CultureInfo.CurrentCulture, ignoreCase: true);
        return Groups
            .SelectMany(group => all
                .Where(item => item.Kind == group.Kind)
                .OrderBy(item => item.Name, comparer)
                .Select(item => item with { Group = group.Title }))
            .ToList();
    }
}
