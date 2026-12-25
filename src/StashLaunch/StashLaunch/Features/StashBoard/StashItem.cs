using StashLaunch.Shared.Interop;
using System.IO;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// Stash に登録した項目の種類。データベースには数値で保存するので、値を変えない。
/// </summary>
public enum StashItemKind
{
    /// <summary>ファイル(ショートカットや実行ファイルを含む)。</summary>
    File = 0,

    /// <summary>フォルダ。</summary>
    Folder = 1,

    /// <summary>Web の URL。</summary>
    Url = 2,

    /// <summary>アプリ。対象は「shell:AppsFolder\」に続く、Windows のアプリの一覧での名前。</summary>
    App = 3,
}

/// <summary>
/// Stash に登録した項目。
/// </summary>
/// <param name="Id">項目の ID。</param>
/// <param name="TabId">置いているタブの ID。</param>
/// <param name="Kind">種類。</param>
/// <param name="Target">起動する対象(パスか URL)。</param>
/// <param name="DisplayName">表示する名前。</param>
/// <param name="Position">タブの中での並び順(0 から)。</param>
/// <param name="Memo">縦型のリストで、名前の下に出すメモ。書いていなければ空。</param>
public sealed record StashItem(long Id, long TabId, StashItemKind Kind, string Target, string DisplayName, int Position, string Memo = "")
{
    /// <summary>
    /// 対象がネットワークの場所にあるかどうか。応答が遅いことがあるので、この PC の中の項目とは分けて調べる。
    /// </summary>
    /// <remarks>パスの形とドライブの種類だけで決め、ネットワークには問い合わせない。</remarks>
    public bool IsRemote
    {
        get
        {
            if (Kind is StashItemKind.Url or StashItemKind.App)
                return false;

            return IsRemotePath(Target, Kernel32.GetDriveTarget, root => new DriveInfo(root).DriveType == DriveType.Network);
        }
    }

    /// <summary>
    /// パスがネットワークの場所にあるかを調べる。
    /// </summary>
    /// <remarks>
    /// subst などでフォルダを割り当てたドライブは、種類を調べるだけで割り当て先の応答を待つので、先に割り当て先のパスへ直す。
    /// </remarks>
    /// <param name="path">パス。</param>
    /// <param name="getDriveTarget">ドライブの名前(「C:」の形)から、割り当て先のデバイスの名前を調べる方法。</param>
    /// <param name="isNetworkDrive">ドライブのルートから、ネットワークドライブかを調べる方法。</param>
    /// <returns>ネットワークの場所なら <see langword="true"/>。</returns>
    internal static bool IsRemotePath(string path, Func<string, string?> getDriveTarget, Func<string, bool> isNetworkDrive)
    {
        const string folderPrefix = @"\??\";

        // 割り当てが輪になっていても終わるよう、たどるのはドライブの文字の数までにする
        for (var i = 0; i < 26; i++)
        {
            // 「//server/share」のような書き方もあるので、区切りをそろえたルートで見分ける
            var root = Path.GetPathRoot(path) ?? string.Empty;
            if (root.StartsWith(@"\\", StringComparison.Ordinal))
                return true;
            if (root.Length < 2 || root[1] != ':')
                return false;
            if (getDriveTarget(root[..2]) is not { } target || !target.StartsWith(folderPrefix, StringComparison.Ordinal))
                return isNetworkDrive(root);

            path = target[folderPrefix.Length..];
            if (path.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// ログに書くときの、項目の呼び名。
    /// </summary>
    /// <remarks>ログは不具合の調査で人に渡すことがあるので、対象のパスや URL は含めない。</remarks>
    public string LogName => $"項目 {Id} ({Kind})";

    /// <summary>
    /// 対象がいまも存在するかを調べる。URL とアプリは調べず、常に存在するとみなす。
    /// </summary>
    /// <returns>存在すれば <see langword="true"/>。</returns>
    public bool Exists() => Kind switch
    {
        StashItemKind.File => System.IO.File.Exists(Target),
        StashItemKind.Folder => Directory.Exists(Target),
        _ => true,
    };
}

/// <summary>
/// 登録する対象の文字列から、種類と表示名を決める。
/// </summary>
public static class StashTarget
{
    /// <summary>表示名から拡張子を取り除くファイルの種類。エクスプローラーでも拡張子を見せないもの。</summary>
    private static readonly string[] HiddenExtensions = [".lnk", ".url", ".appref-ms"];

    /// <summary>
    /// 2 つの対象が同じものかを調べる。パスは大文字と小文字を区別せず、URL は区別する。
    /// </summary>
    /// <param name="kind1">1 つ目の種類。</param>
    /// <param name="target1">1 つ目の対象。</param>
    /// <param name="kind2">2 つ目の種類。</param>
    /// <param name="target2">2 つ目の対象。</param>
    /// <returns>同じものなら <see langword="true"/>。</returns>
    public static bool IsSame(StashItemKind kind1, string target1, StashItemKind kind2, string target2)
    {
        var isUrl1 = kind1 == StashItemKind.Url;
        if (isUrl1 != (kind2 == StashItemKind.Url))
            return false;
        return string.Equals(target1, target2, isUrl1 ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 末尾の区切りや「/」の違いで、同じ場所を別のものとみなさないよう、パスの書き方をそろえる。URL はそのまま返す。
    /// </summary>
    /// <remarks>
    /// 文字だけを見て、ファイルには触れない。ネットワークの場所でも、接続しない。
    /// 短い名前(<c>LONGFO~1</c> の形)は、ファイルを見ないと長い名前とわからないので、直さず、長い名前とは別のものとして扱う。
    /// </remarks>
    /// <param name="target">パスか URL。</param>
    /// <returns>そろえたパスか、そのままの URL。</returns>
    public static string Normalize(string target)
    {
        if (!Path.IsPathFullyQualified(target))
            return target;

        // 「~」があると、GetFullPath が短い名前を直そうとしてファイルを見るので、ファイル名に使えない文字に変えておく
        var full = Path.GetFullPath(target.Replace('~', '|'));
        return Path.TrimEndingDirectorySeparator(full.Replace('|', '~'));
    }

    /// <summary>
    /// 登録する対象の種類と表示名を決める。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <param name="kind">種類。</param>
    /// <param name="displayName">表示名。</param>
    /// <returns>登録できる対象なら <see langword="true"/>。</returns>
    public static bool TryClassify(string target, out StashItemKind kind, out string displayName)
    {
        kind = StashItemKind.File;
        displayName = string.Empty;
        if (string.IsNullOrWhiteSpace(target))
            return false;

        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            kind = StashItemKind.Url;
            displayName = uri.Host;
            return true;
        }

        if (!Path.IsPathFullyQualified(target))
            return false;

        if (Directory.Exists(target))
        {
            kind = StashItemKind.Folder;

            // ドライブのルートは名前が無いので、パスをそのまま見せる
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(target));
            displayName = string.IsNullOrEmpty(name) ? target : name;
            return true;
        }

        kind = StashItemKind.File;
        displayName = FileDisplayName(target);
        return displayName.Length > 0;
    }

    /// <summary>
    /// ファイルの表示名を決める。ショートカットなど、エクスプローラーでも拡張子を見せないものは拡張子を除く。
    /// </summary>
    /// <param name="path">ファイルのパス。</param>
    /// <returns>表示名。</returns>
    public static string FileDisplayName(string path) =>
        HiddenExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(path)
            : Path.GetFileName(path);
}
