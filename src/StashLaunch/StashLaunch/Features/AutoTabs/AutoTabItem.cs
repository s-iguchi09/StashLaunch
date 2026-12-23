using Microsoft.Data.Sqlite;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using System.IO;

namespace StashLaunch.Features.AutoTabs;

/// <summary>
/// 自動で並べるタブ(「よく使う」「履歴」「カテゴリ」)の項目 1 件。
/// </summary>
/// <param name="Kind">種類。</param>
/// <param name="Target">起動する対象。</param>
/// <param name="Name">表示する名前。</param>
/// <param name="IsStashed">利用者のタブのどれかに登録しているかどうか(📌 の印を出す)。</param>
/// <param name="Group">見出し(「カテゴリ」タブだけ)。無ければ空。</param>
public sealed record AutoTabItem(StashItemKind Kind, string Target, string Name, bool IsStashed, string Group = "");

/// <summary>
/// 自動で並べるタブの項目を作るときの、登録済みの項目と索引の引き当て。
/// </summary>
internal sealed class AutoTabCatalog
{
    /// <summary>登録している対象。鍵は <see cref="KeyOf"/>。値は表示名と種類。</summary>
    private readonly Dictionary<string, StashItem> _stashed = new(StringComparer.Ordinal);

    /// <summary>索引の対象。鍵は <see cref="KeyOf"/>。</summary>
    private readonly Dictionary<string, IndexEntry> _indexed = new(StringComparer.Ordinal);

    /// <summary>
    /// すべてのタブの登録と、索引をまとめる。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="index">検索の索引。</param>
    public AutoTabCatalog(SqliteConnection connection, AppIndex index)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, tab_id, kind, target, display_name, position FROM items ORDER BY tab_id, position;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var item = new StashItem(reader.GetInt64(0), reader.GetInt64(1), (StashItemKind)reader.GetInt32(2), reader.GetString(3), reader.GetString(4), reader.GetInt32(5));
                Stashed.Add(item);
                _stashed.TryAdd(KeyOf(item.Kind, item.Target), item);
            }
        }

        foreach (var entry in index.Entries)
            _indexed.TryAdd(KeyOf(entry.Kind, entry.Target), entry);
    }

    /// <summary>すべてのタブに登録している項目。タブと並び順の順。</summary>
    public List<StashItem> Stashed { get; } = [];

    /// <summary>
    /// 同じ対象かを見分ける鍵。URL は大文字と小文字を区別し、ほかは区別しない(<see cref="StashTarget.IsSame"/> と同じ扱い)。
    /// </summary>
    /// <param name="kind">種類。</param>
    /// <param name="target">対象。</param>
    /// <returns>鍵。</returns>
    public static string KeyOf(StashItemKind kind, string target) =>
        kind == StashItemKind.Url ? "url:" + target : "path:" + target.ToUpperInvariant();

    /// <summary>
    /// 対象が登録済みかを調べる。
    /// </summary>
    /// <param name="kind">種類。</param>
    /// <param name="target">対象。</param>
    /// <returns>登録済みなら <see langword="true"/>。</returns>
    public bool IsStashed(StashItemKind kind, string target) => _stashed.ContainsKey(KeyOf(kind, target));

    /// <summary>
    /// 起動ログの対象から、項目を作る。種類と名前は、登録、索引、ログの記録、対象の形の順に探す。
    /// </summary>
    /// <remarks>
    /// ファイルシステムには問い合わせない(ネットワークの場所なら遅いため)。
    /// </remarks>
    /// <param name="target">対象。</param>
    /// <param name="loggedKind">ログに記録した種類。古い記録なら <see langword="null"/>。</param>
    /// <param name="loggedName">ログに記録した名前。古い記録なら <see langword="null"/>。</param>
    /// <returns>項目。</returns>
    public AutoTabItem Resolve(string target, StashItemKind? loggedKind, string? loggedName)
    {
        var kind = loggedKind ?? GuessKind(target);
        var key = KeyOf(kind, target);
        if (_stashed.TryGetValue(key, out var item))
            return new(item.Kind, item.Target, item.DisplayName, true);
        if (_indexed.TryGetValue(key, out var entry))
            return new(entry.Kind, entry.Target, entry.Name, false);
        return new(kind, target, string.IsNullOrEmpty(loggedName) ? GuessName(kind, target) : loggedName, false);
    }

    /// <summary>
    /// 対象の形から種類を推し量る。
    /// </summary>
    /// <param name="target">対象。</param>
    /// <returns>種類。</returns>
    public static StashItemKind GuessKind(string target)
    {
        if (target.StartsWith(IndexEntry.AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
            return StashItemKind.App;
        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return StashItemKind.Url;
        return Path.HasExtension(target) ? StashItemKind.File : StashItemKind.Folder;
    }

    /// <summary>
    /// 対象の形から表示名を作る。
    /// </summary>
    /// <param name="kind">種類。</param>
    /// <param name="target">対象。</param>
    /// <returns>表示名。</returns>
    private static string GuessName(StashItemKind kind, string target)
    {
        if (kind == StashItemKind.Url && Uri.TryCreate(target, UriKind.Absolute, out var uri))
            return uri.Host;
        if (kind == StashItemKind.App)
            return target[IndexEntry.AppsFolderPrefix.Length..];

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(target));
        return string.IsNullOrEmpty(name) ? target : name;
    }
}
