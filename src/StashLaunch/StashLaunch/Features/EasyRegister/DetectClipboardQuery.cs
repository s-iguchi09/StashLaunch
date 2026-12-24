using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.IO;

namespace StashLaunch.Features.EasyRegister;

/// <summary>
/// コピーされているもののうち、登録できるものを読む要求。
/// </summary>
/// <param name="ForStash">
/// 利用者が登録を選んだかどうか。選んだときだけ、ネットワークの場所にもあるかを確かめる。
/// 無くなったフォルダを登録すると、ファイルと取り違えるため。
/// </param>
public sealed record DetectClipboardQuery(bool ForStash = false) : IQuery<IReadOnlyList<string>>;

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
        var targets = await clipboard.ReadTargetsAsync(cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        return targets.Count == 0 ? targets : await Task.Run(() => ExcludeStashed(query.ForStash ? targets.Where(Exists).ToList() : targets), cancellationToken).ConfigureAwait(false);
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

        // ドラッグで登録したものは、渡されたときの書き方のまま保存しているので、そろえてから比べる
        var paths = new PathInspector();
        var items = TabRows.LoadAll(connection, transaction).SelectMany(tab => StashItemRows.LoadTab(connection, transaction, tab.Id))
            .Select(item => (item.Kind, Target: paths.Normalize(item.Target))).ToList();
        return targets.Where(target => !items.Exists(item => StashTarget.IsSame(item.Kind, item.Target, KindOf(target), target))).ToList();
    }

    /// <summary>
    /// 今あるものかを調べる。URL は調べない。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>あれば <see langword="true"/>。</returns>
    private static bool Exists(string target) => StashDropBehavior.IsWebUrl(target) || Path.Exists(target);

    /// <summary>
    /// 登録済みのものと比べるための種類を決める。ファイルとフォルダは区別しないので、ファイルシステムは見ない。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>種類。</returns>
    private static StashItemKind KindOf(string target) =>
        StashDropBehavior.IsWebUrl(target) ? StashItemKind.Url : StashItemKind.File;
}
