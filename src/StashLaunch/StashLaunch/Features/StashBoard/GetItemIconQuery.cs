using StashLaunch.Shared.Mediator;
using System.Windows.Media;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 項目のアイコンを取得する要求。
/// </summary>
/// <param name="Item">項目。</param>
public sealed record GetItemIconQuery(StashItem Item) : IQuery<ImageSource?>;

/// <summary>
/// <see cref="GetItemIconQuery"/> を処理する。
/// </summary>
/// <param name="cache">アイコンのキャッシュ。</param>
public sealed class GetItemIconQueryHandler(IconCache cache) : IQueryHandler<GetItemIconQuery, ImageSource?>
{
    /// <summary>
    /// キャッシュからアイコンを取得する。
    /// </summary>
    public async ValueTask<ImageSource?> HandleAsync(GetItemIconQuery query, CancellationToken cancellationToken) =>
        await cache.GetAsync(query.Item).WaitAsync(cancellationToken);
}
