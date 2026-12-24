using System.IO;
using StashLaunch.Shared.Interop;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// ネットワークへ接続せずに、パスの行き先を見分け、書き方をそろえる。
/// 同じフォルダを何度も調べないよう、読んだリンクを覚えておくので、1 回の処理の間だけ使う。
/// </summary>
/// <param name="readLink">リンクの先を、たどらずに、書かれたまま読む処理。絶対の場所は「\??\」で始まる。ドライブの根元(<c>C:\</c> の形)を渡したら、<c>subst</c> の割り当て先を返す。どちらでもなければ <see langword="null"/> を返す。省くと Windows から読む。</param>
public sealed class PathInspector(Func<string, string?>? readLink = null)
{
    /// <summary>リンクからリンクへたどる数の上限。輪になっていても終わるようにするため。</summary>
    private const int MaxLinks = 32;

    /// <summary>短い名前の印の「~」の代わりに置く、ファイル名に使えない文字。</summary>
    private const char TildeStandIn = '|';

    /// <summary>リンクと割り当ての中で、絶対の場所の先頭に付く印。</summary>
    private const string AbsolutePrefix = @"\??\";

    /// <summary>Windows にそのまま渡すパスの、先頭に付く印。</summary>
    private const string DevicePrefix = @"\\?\";

    /// <summary>リンクの先を読む処理。読む権限が無いときも、リンクではないとみなす。</summary>
    private readonly Func<string, string?> _readLink = readLink ?? (path => IsDriveRoot(path) ? Kernel32.GetSubstTarget(path[..2]) : Kernel32.GetLinkTarget(path));

    /// <summary>調べたフォルダと、リンクをたどった実際の場所。ネットワークに着くものは <see langword="null"/>。</summary>
    private readonly Dictionary<string, string?> _resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// パスがあるかを調べると、ネットワークへ接続するかを調べる。この PC のリンクの先が、ネットワークの場所のこともある。
    /// </summary>
    /// <param name="path">完全修飾のパス。</param>
    /// <returns>接続するか、見分けられなければ <see langword="true"/>。</returns>
    public bool ReachesNetwork(string path)
    {
        // 最後の名前がリンクでも、あるかを調べるだけなら先へは行かないので、親のフォルダまでを見る
        var full = Tidy(path);
        return Resolve(Path.GetDirectoryName(full) ?? full, 0) is null;
    }

    /// <summary>
    /// 末尾の区切りや「/」の違いで、同じ場所を別のものとみなさないよう、パスの書き方をそろえる。
    /// URL はそのまま返す。短い名前(<c>~</c> を含む名前)は、直すために接続することがあるので、ネットワークの場所では直さない。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>そろえたパスか、そのままの URL。</returns>
    public string Normalize(string target)
    {
        if (!Path.IsPathFullyQualified(target))
            return target;

        var full = Tidy(target);
        return full.Contains('~') && !ReachesNetwork(full) ? Path.GetFullPath(full) : full;
    }

    /// <summary>
    /// 区切り、「.」と「..」、末尾の区切りを、文字だけを見てそろえる。
    /// </summary>
    /// <param name="path">パス。</param>
    /// <param name="basePath">相対のパスの基準にするフォルダ。</param>
    /// <returns>そろえた絶対パス。</returns>
    private static string Tidy(string path, string basePath = @"C:\")
    {
        // 「~」があると、GetFullPath が短い名前を直そうとしてファイルを見るので、隠しておく
        var full = Path.GetFullPath(path.Replace('~', TildeStandIn), basePath.Replace('~', TildeStandIn));
        return Path.TrimEndingDirectorySeparator(full.Replace(TildeStandIn, '~'));
    }

    /// <summary>
    /// フォルダのパスを根元から順に見て、リンクを実際の場所に置き換える。
    /// </summary>
    /// <param name="folder">書き方をそろえた絶対パス。</param>
    /// <param name="links">ここまでにたどったリンクの数。</param>
    /// <returns>実際の場所。ネットワークに着くときと、リンクが多すぎるときは <see langword="null"/>。</returns>
    private string? Resolve(string folder, int links)
    {
        if (links > MaxLinks)
            return null;

        var root = Path.GetPathRoot(folder)!;
        if (!_resolved.TryGetValue(root, out var real))
            _resolved[root] = real = ResolveRoot(root, links);
        foreach (var name in folder[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (real is null)
                return null;
            var next = Path.Join(real, name);
            if (!_resolved.TryGetValue(next, out var resolved))
                _resolved[next] = resolved = Follow(next, real, links);
            real = resolved;
        }

        return real;
    }

    /// <summary>
    /// パスの根元の、実際の場所を調べる。サーバーの根元は、読みに行くと接続するので、文字だけで見分ける。ディスクの名前なら、この PC の中とわかる。
    /// </summary>
    /// <param name="root">根元。</param>
    /// <param name="links">ここまでにたどったリンクの数。</param>
    /// <returns>実際の場所。ネットワークに着くときは <see langword="null"/>。</returns>
    private string? ResolveRoot(string root, int links)
    {
        // ドライブの種類を調べるだけでも、割り当て先へ接続することがあるので、割り当てが無いとわかってから調べる。
        // 「\\?\C:\」の形でも、同じドライブの割り当てが効く
        if (root.EndsWith(@":\", StringComparison.Ordinal) && _readLink(root[^3..]) is { } target)
            return FollowTarget(target, root, links);
        return !(root.StartsWith(DevicePrefix, StringComparison.Ordinal) && IsVolume(root[DevicePrefix.Length..])) && StashTarget.IsRemotePath(root) ? null : root;
    }

    /// <summary>
    /// ドライブの根元(<c>C:\</c> の形)かを調べる。
    /// </summary>
    /// <param name="path">パス。</param>
    /// <returns>根元なら <see langword="true"/>。</returns>
    private static bool IsDriveRoot(string path) => path.Length == 3 && path[1] == ':';

    /// <summary>
    /// 「\\?\」を除いたパスが、ディスクの名前(<c>Volume{GUID}\</c>)で始まるかを調べる。
    /// </summary>
    /// <param name="path">パス。</param>
    /// <returns>ディスクの名前で始まれば <see langword="true"/>。</returns>
    private static bool IsVolume(string path) =>
        path.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(path[6..].Split('\\')[0], "B", out _);

    /// <summary>
    /// フォルダがリンクなら、先の実際の場所を調べる。
    /// </summary>
    /// <param name="path">フォルダ。</param>
    /// <param name="parent">親のフォルダの、実際の場所。</param>
    /// <param name="links">ここまでにたどったリンクの数。</param>
    /// <returns>実際の場所。ネットワークに着くときは <see langword="null"/>。</returns>
    private string? Follow(string path, string parent, int links) =>
        _readLink(path) is { } target ? FollowTarget(target, parent, links) : path;

    /// <summary>
    /// リンクか割り当ての先の、実際の場所を調べる。
    /// </summary>
    /// <param name="target">先。</param>
    /// <param name="parent">親のフォルダの、実際の場所。</param>
    /// <param name="links">ここまでにたどったリンクの数。</param>
    /// <returns>実際の場所。ネットワークに着くときは <see langword="null"/>。</returns>
    private string? FollowTarget(string target, string parent, int links)
    {
        if (!target.StartsWith(AbsolutePrefix, StringComparison.Ordinal))
            return Resolve(Tidy(target, parent), links + 1);

        // 絶対の場所は、ディスクの名前とドライブだけを、この PC の中かもしれないとみなす。
        // 「UNC\」や「GLOBALROOT\」など、ほかの書き方は、ネットワークに着くかを見分けられない
        var absolute = target[AbsolutePrefix.Length..];
        if (IsVolume(absolute))
            return Resolve(Tidy(DevicePrefix + absolute), links + 1);
        return absolute.Length >= 2 && char.IsAsciiLetter(absolute[0]) && absolute[1] == ':' && (absolute.Length == 2 || absolute[2] == '\\')
            ? Resolve(Tidy(absolute + '\\'), links + 1)
            : null;
    }
}
