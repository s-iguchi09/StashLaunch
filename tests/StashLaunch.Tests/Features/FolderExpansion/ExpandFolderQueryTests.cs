using AwesomeAssertions;
using StashLaunch.Features.FolderExpansion;
using StashLaunch.Features.StashBoard;
using System.IO;
using Xunit;

namespace StashLaunch.Tests.Features.FolderExpansion;

/// <summary>
/// <see cref="ExpandFolderQueryHandler"/> のテスト。
/// </summary>
public sealed class ExpandFolderQueryTests
{
    /// <summary>上限を超えるファイルがあっても、子のフォルダは先に取って並べる。</summary>
    [Fact]
    public async Task 上限を超えても子のフォルダを先に取る()
    {
        using var directory = new TemporaryDirectory();
        for (var i = 0; i < ExpandFolderQueryHandler.MaxEntries + 5; i++)
            File.WriteAllText(Path.Combine(directory.Path, $"f{i:D3}.txt"), string.Empty);
        Directory.CreateDirectory(Path.Combine(directory.Path, "zz-folder"));

        var contents = await new ExpandFolderQueryHandler().HandleAsync(new ExpandFolderQuery(directory.Path), CancellationToken.None);

        contents.IsTruncated.Should().BeTrue();
        contents.Entries.Should().HaveCount(ExpandFolderQueryHandler.MaxEntries);
        contents.Entries[0].Kind.Should().Be(StashItemKind.Folder);
        contents.Entries[0].Name.Should().Be("zz-folder");
    }

    /// <summary>拡張子を隠すと名前が空になるファイルは、元の名前で出す。</summary>
    [Fact]
    public async Task 拡張子を隠すと空になる名前は元の名前で出す()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(Path.Combine(directory.Path, ".lnk"), string.Empty);
        File.WriteAllText(Path.Combine(directory.Path, "a.lnk"), string.Empty);

        var contents = await new ExpandFolderQueryHandler().HandleAsync(new ExpandFolderQuery(directory.Path), CancellationToken.None);

        contents.Entries.Select(e => e.Name).Should().BeEquivalentTo(".lnk", "a");
    }

    /// <summary>開けないフォルダは、空のフォルダではなく、開けなかったお知らせにする。</summary>
    [Fact]
    public async Task 開けないフォルダはお知らせを返す()
    {
        using var directory = new TemporaryDirectory();

        var contents = await new ExpandFolderQueryHandler().HandleAsync(
            new ExpandFolderQuery(Path.Combine(directory.Path, "missing")), CancellationToken.None);

        contents.Entries.Should().BeEmpty();
        contents.Error.Should().Be("フォルダを開けませんでした。");
    }
}
