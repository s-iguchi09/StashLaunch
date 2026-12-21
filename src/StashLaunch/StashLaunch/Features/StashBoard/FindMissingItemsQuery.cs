using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 項目のうち、対象のファイルやフォルダが見つからないもの(リンク切れ)を調べる要求。
/// </summary>
/// <param name="Items">調べる項目。</param>
public sealed record FindMissingItemsQuery(IReadOnlyList<StashItem> Items) : IQuery<IReadOnlySet<long>>;

/// <summary>
/// <see cref="FindMissingItemsQuery"/> を処理する。
/// </summary>
public sealed class FindMissingItemsQueryHandler : IQueryHandler<FindMissingItemsQuery, IReadOnlySet<long>>
{
    /// <summary>
    /// 見つからない項目の ID を集める。ネットワークのパスは時間がかかることがあるので、UI のスレッドの外で調べる。
    /// </summary>
    public async ValueTask<IReadOnlySet<long>> HandleAsync(FindMissingItemsQuery query, CancellationToken cancellationToken) =>
        await Task.Run<IReadOnlySet<long>>(
            () => query.Items.Where(item => !item.Exists()).Select(item => item.Id).ToHashSet(),
            cancellationToken);
}
