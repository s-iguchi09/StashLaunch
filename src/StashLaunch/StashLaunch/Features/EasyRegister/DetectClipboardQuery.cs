using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.EasyRegister;

/// <summary>
/// コピーされているもののうち、登録できるものを読む要求。
/// </summary>
public sealed record DetectClipboardQuery : IQuery<IReadOnlyList<string>>;

/// <summary>
/// <see cref="DetectClipboardQuery"/> を処理する。
/// </summary>
/// <param name="clipboard">クリップボード。</param>
/// <param name="database">データベース。</param>
public sealed class DetectClipboardQueryHandler(IClipboardReader clipboard, StashDatabase database) : IQueryHandler<DetectClipboardQuery, IReadOnlyList<string>>
{
    /// <summary>
    /// クリップボードを読み、まだどのタブにも登録していないものを返す。
    /// </summary>
    /// <returns>パスか URL の一覧。すべて登録済みのときと、登録できるものが無いときは空。</returns>
    public async ValueTask<IReadOnlyList<string>> HandleAsync(DetectClipboardQuery query, CancellationToken cancellationToken)
    {
        var targets = await clipboard.ReadTargetsAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        return targets.Count == 0 ? targets : await Task.Run(() => ExcludeStashed(targets), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 登録済みのものを除く。別のスレッドで動く。
    /// </summary>
    /// <param name="targets">パスか URL の一覧。</param>
    /// <returns>登録していないもの。</returns>
    private IReadOnlyList<string> ExcludeStashed(IReadOnlyList<string> targets)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var items = TabRows.LoadAll(connection, transaction).SelectMany(tab => StashItemRows.LoadTab(connection, transaction, tab.Id)).ToList();
        return targets.Where(target => !items.Exists(item => StashTarget.IsSame(item.Kind, item.Target, KindOf(target), target))).ToList();
    }

    /// <summary>
    /// 登録済みのものと比べるための種類を決める。ファイルとフォルダは区別しないので、ファイルシステムは見ない。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>種類。</returns>
    private static StashItemKind KindOf(string target) =>
        StashDropBehavior.IsWebUrl(target) ? StashItemKind.Url : StashItemKind.File;
}
