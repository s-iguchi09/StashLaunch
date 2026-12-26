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
    /// フォルダの中を順に読む。読めない下のフォルダと、同じ場所を何度も読むことになるリンクの中は飛ばす。
    /// </summary>
    /// <param name="root">読むフォルダ。</param>
    /// <param name="options">読み方。</param>
    private sealed class Enumerator(string root, EnumerationOptions options) : FileSystemEnumerator<string>(root, options)
    {
        /// <summary>つながらなくなったことを示すエラーの番号。下のフォルダごとに応答を待たないよう、続けずに終える。</summary>
        private static readonly int[] DisconnectedErrors =
        [
            21, // ERROR_NOT_READY
            51, // ERROR_REM_NOT_LIST
            53, // ERROR_BAD_NETPATH
            55, // ERROR_DEV_NOT_EXIST
            59, // ERROR_UNEXP_NET_ERR
            64, // ERROR_NETNAME_DELETED
            67, // ERROR_BAD_NET_NAME
            121, // ERROR_SEM_TIMEOUT
            1231, // ERROR_NETWORK_UNREACHABLE
            1236, // ERROR_CONNECTION_ABORTED
        ];

        /// <summary>中を読む場所。初めのフォルダと、たどったリンクの指す先。</summary>
        private readonly List<string> _places = [WithSeparator(Path.GetFullPath(root))];

        /// <summary>
        /// 項目の絶対パスを返す。
        /// </summary>
        protected override string TransformEntry(ref FileSystemEntry entry) => entry.ToSpecifiedFullPath();

        /// <summary>
        /// 開けないフォルダ(互いを指すリンクなど)があっても、そこだけを飛ばして続ける。
        /// </summary>
        protected override bool ContinueOnError(int error) => !DisconnectedErrors.Contains(error);

        /// <summary>
        /// 下のフォルダの中を読むかを決める。リンクは、まだ読んでいない場所を指すときだけたどる。
        /// </summary>
        /// <remarks>
        /// 上の階層や隣のフォルダを指すリンクをたどると、同じファイルが別のパスで何度も入り、件数の上限を使い切る。
        /// OneDrive のフォルダも再解析ポイントのことがあるので、属性だけでは決めず、指す先があるものだけをリンクとする。
        /// </remarks>
        protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry)
        {
            if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return true;

            try
            {
                if (entry.ToFileSystemInfo().ResolveLinkTarget(returnFinalTarget: true) is not { } target)
                    return true;

                var place = WithSeparator(target.FullName);
                if (_places.Any(known => known.StartsWith(place, StringComparison.OrdinalIgnoreCase) || place.StartsWith(known, StringComparison.OrdinalIgnoreCase)))
                    return false;

                _places.Add(place);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 指す先がわからないリンクは、開いても読めない
                return false;
            }
        }

        /// <summary>
        /// 名前の途中まで同じだけのフォルダを同じ場所とみなさないよう、末尾に区切りを付ける。
        /// </summary>
        /// <param name="path">フォルダの絶対パス。</param>
        /// <returns>末尾に区切りの付いたパス。</returns>
        private static string WithSeparator(string path) => Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
    }
}
