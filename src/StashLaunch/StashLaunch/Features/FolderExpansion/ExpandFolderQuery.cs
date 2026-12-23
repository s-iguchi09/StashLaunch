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
    /// 上限を超えるときも子のフォルダを先に取るよう、フォルダを読んでからファイルを読む。
    /// </summary>
    /// <param name="folder">フォルダの絶対パス。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>中身。</returns>
    private static FolderContents Read(string folder, CancellationToken cancellationToken)
    {
        // 開いたフォルダ自体に入れないときは、空のフォルダと見分けられるよう例外にする(下の catch でお知らせに変える)
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            IgnoreInaccessible = false,
            RecurseSubdirectories = false,
        };

        var folders = new List<FolderEntry>();
        var files = new List<FolderEntry>();
        var truncated = false;
        try
        {
            var directory = new DirectoryInfo(folder);
            foreach (var info in directory.EnumerateDirectories("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (folders.Count >= MaxEntries)
                {
                    truncated = true;
                    break;
                }

                folders.Add(new(StashItemKind.Folder, info.FullName, info.Name));
            }

            if (!truncated)
            {
                foreach (var info in directory.EnumerateFiles("*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (folders.Count + files.Count >= MaxEntries)
                    {
                        truncated = true;
                        break;
                    }

                    // 名前が「.lnk」だけのファイルなどは拡張子を隠すと空になるので、そのときは元の名前を出す
                    var name = StashTarget.FileDisplayName(info.FullName);
                    files.Add(new(StashItemKind.File, info.FullName, name.Length > 0 ? name : info.Name));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new([], false, "フォルダを開けませんでした。");
        }

        var comparer = StringComparer.Create(System.Globalization.CultureInfo.CurrentCulture, ignoreCase: true);
        var sorted = folders.OrderBy(entry => entry.Name, comparer)
            .Concat(files.OrderBy(entry => entry.Name, comparer))
            .ToList();
        return new(sorted, truncated, string.Empty);
    }
}
