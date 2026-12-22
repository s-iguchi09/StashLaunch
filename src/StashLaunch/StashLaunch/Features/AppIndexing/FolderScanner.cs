using StashLaunch.Features.StashBoard;
using System.IO;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// フォルダの中のファイルとフォルダを読む。隠しファイルとシステムのファイルは飛ばす。
/// </summary>
public static class FolderScanner
{
    /// <summary>1 つのフォルダから読む件数の上限。これを超えたら残りは読まない。</summary>
    public const int MaxEntries = 50_000;

    /// <summary>下の階層を読む深さの上限。</summary>
    private const int MaxDepth = 8;

    /// <summary>
    /// フォルダの中を読む。
    /// </summary>
    /// <param name="root">読むフォルダ。</param>
    /// <param name="recursive">下の階層まで読むかどうか。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>読んだ項目と、上限で打ち切ったかどうか。フォルダが無ければ空。</returns>
    public static (IReadOnlyList<IndexEntry> Entries, bool Truncated) Scan(string root, bool recursive, CancellationToken cancellationToken)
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
        foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entries.Count >= MaxEntries)
                return (entries, true);

            if (StashTarget.TryClassify(path, out var kind, out var name))
                entries.Add(new(kind, path, name, Path.GetDirectoryName(path) ?? string.Empty));
        }

        return (entries, false);
    }
}
