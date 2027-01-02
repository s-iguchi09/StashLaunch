using System.IO;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューからの登録のテスト。
/// </summary>
public class StashFromContextMenuCommandTests
{
    /// <summary>タブの ID。</summary>
    private const long Tab = StashDatabase.DefaultTabId;

    /// <summary>新しいものは末尾に置き、すでにあるものは動かさない。</summary>
    [Fact]
    public async Task Stash_新しいものは末尾に置きすでにあるものは動かさない()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var folder = context.CreateFolder("資料");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b], 0));

        var result = await context.Mediator.SendAsync(new StashFromContextMenuCommand(Tab, [folder, a]));

        result.Added.Should().Equal("資料");
        result.Existing.Should().Equal("a.txt");
        result.Skipped.Should().Be(0);
        (await context.TargetsAsync()).Should().Equal(a, b, folder);
    }

    /// <summary>見つからないパスと URL は登録せず、数だけ返す。同じパスが重なっても 1 つとして扱う。</summary>
    [Fact]
    public async Task Stash_登録できないものは数だけ返す()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var missing = Path.Combine(Path.GetDirectoryName(a)!, "存在しない.txt");

        var result = await context.Mediator.SendAsync(new StashFromContextMenuCommand(Tab, [a, a.ToUpperInvariant(), missing, "https://example.com/"]));

        result.Added.Should().Equal("a.txt");
        result.Skipped.Should().Be(2);
        (await context.TargetsAsync()).Should().Equal(a);
    }

    /// <summary>1,000 個を一度に選んでも、選んだ順にすべて登録する。</summary>
    [Fact]
    public async Task Stash_大量に選んでもすべて登録する()
    {
        using var context = new StashTestContext();
        var files = Enumerable.Range(0, 1000).Select(i => context.CreateFile($"{i}.txt")).ToList();

        var result = await context.Mediator.SendAsync(new StashFromContextMenuCommand(Tab, files));

        result.Added.Should().HaveCount(1000);
        (await context.TargetsAsync()).Should().Equal(files);
    }

    /// <summary>選んだタブにだけ登録し、最初のタブは変えない。</summary>
    [Fact]
    public async Task Stash_選んだタブにだけ登録する()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 0));
        var work = await context.Mediator.SendAsync(new AddTabCommand("仕事"));

        var result = await context.Mediator.SendAsync(new StashFromContextMenuCommand(work.Id, [a, b]));

        result.Tab!.Id.Should().Be(work.Id);
        result.Added.Should().Equal("a.txt", "b.txt");
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(work.Id))).Select(item => item.Target).Should().Equal(a, b);
        (await context.TargetsAsync()).Should().Equal(a);
    }

    /// <summary>選んだタブが消されていたら、どこにも登録しない。</summary>
    [Fact]
    public async Task Stash_タブが無ければ登録しない()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");

        var result = await context.Mediator.SendAsync(new StashFromContextMenuCommand(99, [a]));

        result.Tab.Should().BeNull();
        result.Added.Should().BeEmpty();
        (await context.TargetsAsync()).Should().BeEmpty();
    }

    /// <summary>何も変わらないときは、データベースを書き換えない。</summary>
    [Fact]
    public async Task Stash_すでにあるものだけなら並びを変えない()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b], 0));

        var result = await context.Mediator.SendAsync(new StashFromContextMenuCommand(Tab, [b]));

        result.Added.Should().BeEmpty();
        result.Existing.Should().Equal("b.txt");
        (await context.TargetsAsync()).Should().Equal(a, b);
    }
}
