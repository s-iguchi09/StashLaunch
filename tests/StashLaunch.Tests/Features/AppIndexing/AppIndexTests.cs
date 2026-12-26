using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using System.IO;

namespace StashLaunch.Tests.Features.AppIndexing;

/// <summary>
/// 検索の索引のテスト。
/// </summary>
public class AppIndexTests
{
    /// <summary>元ごとに置き換え、同じ対象はアプリの一覧のものを残す。</summary>
    [Fact]
    public void Replace_元ごとに置き換えて同じ対象をまとめる()
    {
        using var index = new AppIndex();
        index.Replace(IndexerService.DesktopSource, [new(StashItemKind.File, @"C:\a.lnk", "desktop", ""), new(StashItemKind.File, @"C:\b.txt", "b", "")]);
        index.Replace(IndexerService.AppsSource, [new(StashItemKind.File, @"c:\A.LNK", "app", "")]);

        index.Entries.Select(entry => entry.Name).Should().Equal("app", "b");

        index.Replace(IndexerService.DesktopSource, []);
        index.Entries.Select(entry => entry.Name).Should().Equal("app");
    }

    /// <summary>複数のスレッドから同時に置き換えても、最後の中身が欠けず、読む側は途中の一覧を見ない。</summary>
    [Fact]
    public void Replace_同時に置き換えても欠けない()
    {
        using var index = new AppIndex();

        Parallel.For(0, 200, i =>
        {
            index.Replace($"元{i % 4}", [new(StashItemKind.File, $@"C:\{i % 4}.txt", "a", ""), new(StashItemKind.File, @"C:\same.txt", "b", "")]);
            index.Entries.Select(entry => entry.Target).Should().OnlyHaveUniqueItems();
        });

        index.Entries.Select(entry => entry.Target).Should().BeEquivalentTo(@"C:\0.txt", @"C:\1.txt", @"C:\2.txt", @"C:\3.txt", @"C:\same.txt");
    }

    /// <summary>フォルダの中を読み、隠しファイルは飛ばす。</summary>
    [Fact]
    public void FolderScanner_隠しファイルを飛ばす()
    {
        using var directory = new TemporaryDirectory();
        var sub = Directory.CreateDirectory(Path.Combine(directory.Path, "資料")).FullName;
        File.WriteAllText(Path.Combine(sub, "見積.xlsx"), "");
        var hidden = Path.Combine(directory.Path, "hidden.txt");
        File.WriteAllText(hidden, "");
        File.SetAttributes(hidden, FileAttributes.Hidden);

        var (top, _) = FolderScanner.Scan(directory.Path, false, CancellationToken.None);
        var (all, truncated) = FolderScanner.Scan(directory.Path, true, CancellationToken.None);

        top.Select(entry => entry.Name).Should().Equal("資料");
        all.Select(entry => (entry.Kind, entry.Name)).Should().BeEquivalentTo([(StashItemKind.Folder, "資料"), (StashItemKind.File, "見積.xlsx")]);
        truncated.Should().BeFalse();
    }
}
