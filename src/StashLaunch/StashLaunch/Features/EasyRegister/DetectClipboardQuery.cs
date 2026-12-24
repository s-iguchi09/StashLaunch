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
/// 利用者が登録を選んだかどうか。選んだときだけ、ファイルに触れて、あるかを確かめる。窓を出しただけで、ネットワークへ接続しないため。
/// 無くなったフォルダを登録すると、ファイルと取り違えるので、登録の前には確かめる。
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
        if (targets.Count == 0)
            return targets;

        // 登録済みの、応答の遅い場所のものを待たないよう、除いてからあるかを調べる
        return await Task.Run(
            () =>
            {
                var remaining = ExcludeStashed(targets);
                if (!query.ForStash)
                    return remaining;

                // 短い名前(「~」を含む名前)は、ファイルを見ないと直せないので、ここで直して、もう一度除く
                var existing = remaining.Where(Exists).ToList();
                return existing.Exists(HasShortName) ? ExcludeStashed(existing.ConvertAll(target => HasShortName(target) ? Path.GetFullPath(target) : target)) : existing;
            },
            cancellationToken).ConfigureAwait(false);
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
        var items = TabRows.LoadAll(connection, transaction).SelectMany(tab => StashItemRows.LoadTab(connection, transaction, tab.Id))
            .ToLookup(item => item.Kind == StashItemKind.Url, item => StashTarget.Normalize(item.Target));

        // StashTarget.IsSame と同じく、URL は大文字と小文字を区別し、パスは区別しない。ファイルとフォルダは区別しない
        var urls = items[true].ToHashSet(StringComparer.Ordinal);
        var files = items[false].ToHashSet(StringComparer.OrdinalIgnoreCase);
        return targets.Where(target => !(StashDropBehavior.IsWebUrl(target) ? urls : files).Contains(target)).ToList();
    }

    /// <summary>
    /// 短い名前を含むかもしれないパスかを調べる。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>含むかもしれなければ <see langword="true"/>。</returns>
    private static bool HasShortName(string target) => target.Contains('~') && !StashDropBehavior.IsWebUrl(target);

    /// <summary>
    /// 今あるものかを調べる。URL は調べない。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>あれば <see langword="true"/>。</returns>
    private static bool Exists(string target) => StashDropBehavior.IsWebUrl(target) || Path.Exists(target);
}
