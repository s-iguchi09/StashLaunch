using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using System.IO;

namespace StashLaunch.Tests.Features.AppIndexing;

/// <summary>
/// <see cref="IndexerService"/> のテスト。
/// </summary>
public class IndexerServiceTests
{
    /// <summary>指定のフォルダを入れ替えると、新しいフォルダを読み直し、前のフォルダの項目は消える。</summary>
    [Fact]
    public async Task UpdateFolders_入れ替えたフォルダを読み直す()
    {
        using var directory = new TemporaryDirectory();
        var first = Directory.CreateDirectory(Path.Combine(directory.Path, "First")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(directory.Path, "Second")).FullName;
        File.WriteAllText(Path.Combine(first, "a.txt"), string.Empty);
        File.WriteAllText(Path.Combine(second, "b.txt"), string.Empty);
        using var index = new AppIndex();
        using var indexer = new IndexerService(index, NullLogger<IndexerService>.Instance);

        indexer.UpdateFolders([first]);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["a.txt"]));
        indexer.UpdateFolders([second, "relative"]);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["b.txt"]));

        // 新しいフォルダは見張っているので、足したファイルも索引に入る
        File.WriteAllText(Path.Combine(second, "c.txt"), string.Empty);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["b.txt", "c.txt"]), TimeSpan.FromSeconds(15));
    }

    /// <summary>見張っているフォルダの名前が変わり、同じ場所に別のフォルダができたら、新しい方を読み直して見張る。知らせもエラーも出ないため。</summary>
    [Fact]
    public async Task EnsureWatchers_別のフォルダに替わったら見張り直す()
    {
        using var directory = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(directory.Path, "Tools")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), string.Empty);
        using var index = new AppIndex();
        using var indexer = new IndexerService(index, NullLogger<IndexerService>.Instance);
        indexer.UpdateFolders([folder]);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["a.txt"]));

        Directory.Move(folder, folder + "-old");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "b.txt"), string.Empty);
        indexer.EnsureWatchers(rescan: true);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["b.txt"]), TimeSpan.FromSeconds(15));

        File.WriteAllText(Path.Combine(folder, "c.txt"), string.Empty);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["b.txt", "c.txt"]), TimeSpan.FromSeconds(15));
    }

    /// <summary>まだ無いフォルダは、できたら読んで見張る。消えたら、その項目も消す。</summary>
    [Fact]
    public async Task EnsureWatchers_できたフォルダを読み消えたフォルダの項目を消す()
    {
        using var directory = new TemporaryDirectory();
        var folder = Path.Combine(directory.Path, "Later");
        using var index = new AppIndex();
        using var indexer = new IndexerService(index, NullLogger<IndexerService>.Instance);
        indexer.UpdateFolders([folder]);

        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), string.Empty);
        indexer.EnsureWatchers(rescan: true);
        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["a.txt"]), TimeSpan.FromSeconds(15));

        Directory.Move(folder, folder + "-old");
        indexer.EnsureWatchers(rescan: true);
        await WaitUntilAsync(() => NamesOf(index).Count == 0, TimeSpan.FromSeconds(15));
    }

    /// <summary>つながらないネットワークのフォルダは、前に読んだ項目を重ねずに残し、ほかのフォルダは読む。</summary>
    [Fact]
    public async Task つながらない共有フォルダの項目を残す()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "b.txt"), string.Empty);
        var share = $@"\\127.0.0.1\none-{Guid.NewGuid():N}";
        using var index = new AppIndex();
        index.Replace(IndexerService.FoldersSource, [new(StashItemKind.File, share + @"\sub\a.txt", "a.txt", share + @"\sub")]);
        using var indexer = new IndexerService(index, NullLogger<IndexerService>.Instance);

        indexer.UpdateFolders([share, share + @"\sub", directory.Path]);

        await WaitUntilAsync(() => NamesOf(index).SequenceEqual(["a.txt", "b.txt"]), TimeSpan.FromSeconds(30));
    }

    /// <summary>書き方が違っても、この PC の中のフォルダと、ネットワークの場所を見分ける。</summary>
    /// <param name="folder">フォルダ。</param>
    /// <param name="expected">ネットワークの場所かどうか。</param>
    [Theory]
    [InlineData(@"\\server\share", true)]
    [InlineData(@"\\?\UNC\server\share", true)]
    [InlineData(@"\\?\C:\Tools", false)]
    [InlineData(@"C:\Tools", false)]
    public void IsRemote_書き方によらず見分ける(string folder, bool expected) => IndexerService.IsRemote(folder).Should().Be(expected);

    /// <summary>変更が多すぎて取りこぼしただけなら見張りは続いており、ほかのエラーなら止まっている。</summary>
    [Fact]
    public void IsStopped_取りこぼしと停止を見分ける()
    {
        IndexerService.IsStopped(new InternalBufferOverflowException()).Should().BeFalse();
        IndexerService.IsStopped(new System.ComponentModel.Win32Exception(5)).Should().BeTrue();
    }

    /// <summary>止めた後の変更や、2 回の破棄で、例外を出さず、索引も変えない。</summary>
    [Fact]
    public async Task Dispose_止めた後は何もしない()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "a.txt"), string.Empty);
        using var index = new AppIndex();
        var indexer = new IndexerService(index, NullLogger<IndexerService>.Instance);

        indexer.Dispose();
        indexer.UpdateFolders([directory.Path]);
        indexer.EnsureWatchers(rescan: true);
        await Task.Delay(100);
        indexer.Dispose();

        index.Entries.Should().BeEmpty();
    }

    /// <summary>
    /// 指定のフォルダから作った項目の名前を、名前の順に返す。
    /// </summary>
    /// <param name="index">索引。</param>
    /// <returns>名前。</returns>
    private static List<string> NamesOf(AppIndex index) =>
        index.EntriesOf(IndexerService.FoldersSource).Select(entry => entry.Name).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// 条件が満たされるまで待つ。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <param name="timeout">打ち切るまでの長さ。省くと 5 秒。</param>
    /// <returns>待ち終わり。</returns>
    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(20);
        }
    }
}
