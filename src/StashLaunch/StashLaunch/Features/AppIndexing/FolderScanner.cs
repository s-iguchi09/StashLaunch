using StashLaunch.Features.StashBoard;
using System.IO;
using System.IO.Enumeration;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// フォルダの中のファイルとフォルダを読む。隠しファイルとシステムのファイルは飛ばす。
/// </summary>
public static class FolderScanner
{
    /// <summary>1 つのフォルダから読む件数の上限。これを超えたら残りは読まない。</summary>
    public const int MaxEntries = 50_000;

    /// <summary>下の階層を読む深さの上限。</summary>
    internal const int MaxDepth = 8;

    /// <summary>
    /// フォルダの中を読む。
    /// </summary>
    /// <param name="root">読むフォルダ。</param>
    /// <param name="recursive">下の階層まで読むかどうか。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <param name="maxEntries">件数の上限。</param>
    /// <returns>読んだ項目と、上限で打ち切ったかどうか。フォルダが無ければ空。</returns>
    /// <exception cref="IOException">読んでいる途中で、ネットワークの場所につながらなくなったとき。</exception>
    public static (IReadOnlyList<IndexEntry> Entries, bool Truncated) Scan(string root, bool recursive, CancellationToken cancellationToken, int maxEntries = MaxEntries)
    {
        var entries = new List<IndexEntry>();
        if (!Directory.Exists(root))
            return (entries, false);

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            MaxRecursionDepth = MaxDepth,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        using var enumerator = new Enumerator(root, options);
        while (enumerator.MoveNext())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entries.Count >= maxEntries)
                return (entries, true);

            var path = enumerator.Current;
            if (StashTarget.TryClassify(path, out var kind, out var name))
                entries.Add(new(kind, path, name, Path.GetDirectoryName(path) ?? string.Empty));
        }

        return (entries, false);
    }

    /// <summary>
    /// そのフォルダだけを飛ばして、ほかを読み続けてよいエラーかを調べる。
    /// </summary>
    /// <remarks>
    /// 装置の故障やネットワークの切断まで飛ばすと、一部しか読めていない結果で、前に作った索引を置き換えてしまう。
    /// アクセスの拒否と、見つからないフォルダは、<see cref="EnumerationOptions.IgnoreInaccessible"/> が飛ばす。
    /// </remarks>
    /// <param name="error">Windows のエラーの番号。</param>
    /// <returns>飛ばしてよければ <see langword="true"/>。</returns>
    internal static bool IsSkippable(int error) => error is
        1392 // ERROR_FILE_CORRUPT
        or 1920 // ERROR_CANT_ACCESS_FILE
        or 1921 // ERROR_CANT_RESOLVE_FILENAME
        or 4390 // ERROR_NOT_A_REPARSE_POINT
        or 4392 // ERROR_INVALID_REPARSE_DATA
        or 4393 // ERROR_REPARSE_TAG_INVALID
        or 4394; // ERROR_REPARSE_TAG_MISMATCH

    /// <summary>
    /// 名前の途中まで同じだけのフォルダを同じ場所とみなさないよう、末尾に区切りを付ける。ドライブの直下のように、もう付いていれば足さない。
    /// </summary>
    /// <param name="path">フォルダの絶対パス。</param>
    /// <returns>末尾に区切りの付いたパス。</returns>
    internal static string WithSeparator(string path) =>
        Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;

    /// <summary>
    /// フォルダの中を順に読む。読めない下のフォルダと、同じ場所を何度も読むことになるリンクの中は飛ばす。
    /// </summary>
    /// <param name="root">読むフォルダ。</param>
    /// <param name="options">読み方。</param>
    private sealed class Enumerator(string root, EnumerationOptions options) : FileSystemEnumerator<string>(root, options)
    {
        /// <summary>初めのフォルダ。</summary>
        private readonly string _root = WithSeparator(Path.GetFullPath(root));

        /// <summary>たどったリンクと、その指す先。</summary>
        private readonly List<(string Link, string Place)> _links = [];

        /// <summary>
        /// 項目の絶対パスを返す。
        /// </summary>
        protected override string TransformEntry(ref FileSystemEntry entry) => entry.ToSpecifiedFullPath();

        /// <summary>
        /// 開けないフォルダ(互いを指すリンクなど)があっても、そこだけを飛ばして続ける。
        /// </summary>
        protected override bool ContinueOnError(int error) => IsSkippable(error);

        /// <summary>
        /// 下のフォルダの中を読むかを決める。リンクは、まだ読んでいない場所を指すときだけたどる。
        /// </summary>
        /// <remarks>
        /// 上の階層や隣のフォルダを指すリンクをたどると、同じファイルが別のパスで何度も入り、件数の上限を使い切る。
        /// OneDrive のフォルダも再解析ポイントのことがあるので、属性だけでは決めず、指す先があるものだけをリンクとする。
        /// </remarks>
        protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry)
        {
            var path = WithSeparator(entry.ToFullPath());
            if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return !IsReadThroughLink(path);

            try
            {
                if (entry.ToFileSystemInfo().ResolveLinkTarget(returnFinalTarget: true) is not { } target)
                    return !IsReadThroughLink(path);

                var place = WithSeparator(target.FullName);
                if (IsInside(place, _root) || IsInside(_root, place) || _links.Any(known => IsInside(place, known.Place)))
                    return false;

                _links.Add((path, place));
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 指す先がわからないリンクは、開いても読めない
                return false;
            }
        }

        /// <summary>
        /// リンクの中のフォルダが、別のリンクからもう読んだ場所かを調べる。先に下のフォルダを、後から上のフォルダを指すリンクがあるときに当たる。
        /// </summary>
        /// <param name="path">末尾に区切りの付いた、フォルダのパス。</param>
        /// <returns>もう読んだ場所なら <see langword="true"/>。</returns>
        private bool IsReadThroughLink(string path)
        {
            // リンクの中のリンクでは、内側のリンクの指す先で考える
            var (link, place) = _links.Where(known => IsInside(path, known.Link)).DefaultIfEmpty().MaxBy(known => known.Link?.Length);
            return link is not null
                && _links.Any(known => string.Equals(known.Place, place + path[link.Length..], StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 場所が、別の場所と同じか、その中にあるかを調べる。
        /// </summary>
        /// <param name="path">末尾に区切りの付いたパス。</param>
        /// <param name="parent">末尾に区切りの付いた、別の場所のパス。</param>
        /// <returns>同じか、中にあれば <see langword="true"/>。</returns>
        private static bool IsInside(string path, string parent) => path.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }
}
