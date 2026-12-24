using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared;
using StashLaunch.ShellExtension;
using System.IO;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューに並べるタブの一覧のファイルのテスト。
/// </summary>
public class WriteContextMenuTabsCommandTests
{
    /// <summary>書いたものを読むと、並び順のまま元のタブに戻る。書き直すと新しい一覧になる。</summary>
    [Fact]
    public async Task Handle_書いたものを読むと元のタブに戻る()
    {
        using var directory = new TemporaryDirectory();
        var paths = new AppPaths(directory.Path);
        var handler = new WriteContextMenuTabsCommandHandler(paths, NullLogger<WriteContextMenuTabsCommandHandler>.Instance);
        var file = Path.Combine(paths.DataDirectory, TabListFile.FileName);

        await handler.HandleAsync(new([new(1, "Stash", 0), new(7, "仕事 📁", 1)]), default);
        TabListFile.Parse(File.ReadAllText(file)).Should().Equal(new TabEntry(1, "Stash"), new TabEntry(7, "仕事 📁"));

        await handler.HandleAsync(new([new(7, "資料", 0), new(1, "Stash", 1)]), default);
        TabListFile.Parse(File.ReadAllText(file)).Should().Equal(new TabEntry(7, "資料"), new TabEntry(1, "Stash"));
        Directory.GetFiles(paths.DataDirectory).Should().ContainSingle();
    }

    /// <summary>名前に改行やタブ文字があっても、ほかの行と混ざらない。</summary>
    [Fact]
    public void Format_名前の改行とタブ文字は空白にする()
    {
        TabListFile.Parse(TabListFile.Format([new(2, "a\nb\tc"), new(3, "d")])).Should().Equal(new TabEntry(2, "a b c"), new TabEntry(3, "d"));
    }

    /// <summary>形の正しくない行は捨て、残りを読む。</summary>
    [Fact]
    public void Parse_形の正しくない行は捨てる()
    {
        TabListFile.Parse("x\ty\n\n5\n6\t\n-1\tz\n8\t良い\n").Should().Equal(new TabEntry(8, "良い"));
    }
}
