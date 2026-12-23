using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using System.IO;

namespace StashLaunch.Features.FolderExpansion;

/// <summary>
/// フォルダの中の 1 件。
/// </summary>
/// <param name="Kind">種類(ファイルかフォルダ)。</param>
/// <param name="Path">絶対パス。</param>
/// <param name="Name">表示する名前。</param>
public sealed record FolderEntry(StashItemKind Kind, string Path, string Name);

/// <summary>
/// フォルダの中身。
/// </summary>
/// <param name="Entries">中の項目。フォルダを先に、名前の順で並べる。</param>
/// <param name="IsTruncated">多すぎて途中で打ち切ったかどうか。</param>
/// <param name="Error">開けなかったときの理由。開けたときは空。</param>
public sealed record FolderContents(IReadOnlyList<FolderEntry> Entries, bool IsTruncated, string Error);

/// <summary>
/// フォルダの中身を取得する要求(エクスプローラーを開かずに中のファイルを開くため)。
/// </summary>
/// <param name="Folder">フォルダの絶対パス。</param>
public sealed record ExpandFolderQuery(string Folder) : IQuery<FolderContents>;

/// <summary>
/// <see cref="ExpandFolderQuery"/> を処理する。
/// </summary>
public sealed class ExpandFolderQueryHandler : IQueryHandler<ExpandFolderQuery, FolderContents>
{
    /// <summary>並べる項目の数の上限。</summary>
    public const int MaxEntries = 300;

    /// <summary>
    /// フォルダの中身を読む。ネットワークの場所では遅いことがあるので、別のスレッドで行う。
    /// </summary>
    public ValueTask<FolderContents> HandleAsync(ExpandFolderQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(() => Read(query.Folder, cancellationToken), cancellationToken));

    /// <summary>
    /// フォルダの中身を読む。隠しファイルとシステムのファイルは除く。
    /// </summary>
    /// <param name="folder">フォルダの絶対パス。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>中身。</returns>
    private static FolderContents Read(string folder, CancellationToken cancellationToken)
    {
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
        };

        var entries = new List<FolderEntry>();
        var truncated = false;
        try
        {
            foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entries.Count >= MaxEntries)
                {
                    truncated = true;
                    break;
                }

                if (info is DirectoryInfo)
                    entries.Add(new(StashItemKind.Folder, info.FullName, info.Name));
                else
                    entries.Add(new(StashItemKind.File, info.FullName, StashTarget.FileDisplayName(info.FullName)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new([], false, "フォルダを開けませんでした。");
        }

        var comparer = StringComparer.Create(System.Globalization.CultureInfo.CurrentCulture, ignoreCase: true);
        var sorted = entries
            .OrderBy(entry => entry.Kind == StashItemKind.Folder ? 0 : 1)
            .ThenBy(entry => entry.Name, comparer)
            .ToList();
        return new(sorted, truncated, string.Empty);
    }
}
