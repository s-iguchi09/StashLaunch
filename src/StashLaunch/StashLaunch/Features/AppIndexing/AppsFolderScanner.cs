using StashLaunch.Features.StashBoard;
using System.Runtime.InteropServices;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// Windows の「すべてのアプリ」(shell:AppsFolder)に並ぶアプリを読む。スタートメニューのアプリとストアアプリの両方が、表示名つきで並ぶ。
/// </summary>
public static class AppsFolderScanner
{
    /// <summary>
    /// アプリの一覧を読む。エクスプローラーの COM を使うので、STA のスレッドで呼ぶ。
    /// </summary>
    /// <returns>アプリの一覧。</returns>
    public static IReadOnlyList<IndexEntry> Scan()
    {
        var entries = new List<IndexEntry>();
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Shell.Application を作れません。");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            dynamic items = folder.Items();
            foreach (var item in items)
            {
                try
                {
                    string name = item.Name;
                    string path = item.Path;
                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(path))
                        entries.Add(new(StashItemKind.App, IndexEntry.AppsFolderPrefix + path, name, "アプリ"));
                }
                finally
                {
                    Marshal.FinalReleaseComObject(item);
                }
            }

            Marshal.FinalReleaseComObject(items);
            Marshal.FinalReleaseComObject(folder);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }

        return entries;
    }
}
