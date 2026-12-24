using System.IO;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// ネットワークへ接続せずに、パスの行き先を見分け、書き方をそろえる。
/// 同じフォルダを何度も調べないよう、読んだリンクを覚えておくので、1 回の処理の間だけ使う。
/// </summary>
/// <param name="readLink">リンクの先を、たどらずに読む処理。リンクでなければ <see langword="null"/> を返す。省くと Windows から読む。</param>
public sealed class PathInspector(Func<string, string?>? readLink = null)
{
    /// <summary>リンクからリンクへたどる数の上限。輪になっていても終わるようにするため。</summary>
    private const int MaxLinks = 32;

    /// <summary>短い名前の印の「~」の代わりに置く、ファイル名に使えない文字。</summary>
    private const char TildeStandIn = '|';

    /// <summary>リンクの先を読む処理。読む権限が無いときも、リンクではないとみなす。</summary>
    private readonly Func<string, string?> _readLink = readLink ?? (path => new FileInfo(path).LinkTarget);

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
        return StashTarget.IsRemotePath(full) || (Path.GetDirectoryName(full) is { } parent && Resolve(parent, 0) is null);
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
        if (links > MaxLinks || StashTarget.IsRemotePath(folder))
            return null;

        var real = Path.GetPathRoot(folder)!;
        foreach (var name in folder[real.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Join(real, name);
            if (!_resolved.TryGetValue(next, out var resolved))
                _resolved[next] = resolved = Follow(next, real, links);
            if (resolved is null)
                return null;
            real = resolved;
        }

        return real;
    }

    /// <summary>
    /// フォルダがリンクなら、先の実際の場所を調べる。
    /// </summary>
    /// <param name="path">フォルダ。</param>
    /// <param name="parent">親のフォルダの、実際の場所。</param>
    /// <param name="links">ここまでにたどったリンクの数。</param>
    /// <returns>実際の場所。ネットワークに着くときは <see langword="null"/>。</returns>
    private string? Follow(string path, string parent, int links)
    {
        var target = _readLink(path);

        if (target is null)
            return path;

        // フォルダに割り当てたディスクは、この PC の中なので、そのままのパスで続ける。
        // 同じ名前で始まる相対のリンクと見分けられないので、相対のリンクだとしてもネットワークに着かないことを確かめる
        if (target.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase))
            return Resolve(Tidy(target, parent), links + 1) is null ? null : path;

        // 「\??\UNC\」の大文字と小文字が違うと、先頭が「\\」にならずに届く
        return target.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) ? null : Resolve(Tidy(target, parent), links + 1);
    }
}
