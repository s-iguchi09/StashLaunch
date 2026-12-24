using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.AppIndexing;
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
