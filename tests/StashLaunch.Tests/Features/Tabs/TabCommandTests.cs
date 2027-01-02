using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Features.Tabs;

/// <summary>
/// タブの要求(追加、名前の変更、並べ替え、削除、元に戻す操作、すべて外す操作、移動)のテスト。
/// </summary>
public class TabCommandTests
{
    /// <summary>名前が空なら、ほかと重ならない「タブ n」で末尾に追加する。</summary>
    [Fact]
    public async Task AddTab_空の名前は番号を振って末尾に追加する()
    {
        using var context = new StashTestContext();

        var first = await context.Mediator.SendAsync(new AddTabCommand("  "));
        var named = await context.Mediator.SendAsync(new AddTabCommand("案件"));
        await context.Mediator.SendAsync(new RenameTabCommand(first.Id, "タブ 3"));
        var next = await context.Mediator.SendAsync(new AddTabCommand(string.Empty));

        first.Name.Should().Be("タブ 2");
        named.Position.Should().Be(2);
        next.Name.Should().Be("タブ 4", "「タブ 3」はもう使われている");
        (await NamesAsync(context)).Should().Equal("Stash", "タブ 3", "案件", "タブ 4");
    }

    /// <summary>名前は前後の空白を除き、長すぎれば切る。空白だけの名前には変えない。</summary>
    [Fact]
    public async Task RenameTab_空白を除き空なら変えない()
    {
        using var context = new StashTestContext();
        var tab = await context.Mediator.SendAsync(new AddTabCommand("a"));

        var renamed = await context.Mediator.SendAsync(new RenameTabCommand(tab.Id, "  " + new string('x', 50) + "  "));
        var empty = await context.Mediator.SendAsync(new RenameTabCommand(tab.Id, "   "));

        renamed.Should().BeTrue();
        empty.Should().BeFalse();
        (await NamesAsync(context))[1].Should().Be(new string('x', TabRows.MaxNameLength));
    }

    /// <summary>指定の位置へ動かし、ほかのタブを詰める。</summary>
    [Fact]
    public async Task ReorderTab_指定の位置へ動かす()
    {
        using var context = new StashTestContext();
        await context.Mediator.SendAsync(new AddTabCommand("a"));
        var b = await context.Mediator.SendAsync(new AddTabCommand("b"));

        await context.Mediator.SendAsync(new ReorderTabCommand(b.Id, 0));

        var tabs = await context.Mediator.QueryAsync(new GetTabsQuery());
        tabs.Select(tab => tab.Name).Should().Equal("b", "Stash", "a");
        tabs.Select(tab => tab.Position).Should().Equal(0, 1, 2);
    }

    /// <summary>タブを項目ごと消し、戻すと元の位置に項目ごと戻る。最初のタブは消さない。</summary>
    [Fact]
    public async Task DeleteTab_と_RestoreTab_で項目ごと戻る()
    {
        using var context = new StashTestContext();
        var a = await context.Mediator.SendAsync(new AddTabCommand("a"));
        await context.Mediator.SendAsync(new AddTabCommand("b"));
        var files = new[] { context.CreateFile("x.txt"), context.CreateFile("y.txt") };
        await context.Mediator.SendAsync(new StashItemsCommand(a.Id, files, 0));

        var refused = await context.Mediator.SendAsync(new DeleteTabCommand(StashDatabase.DefaultTabId));
        var deleted = await context.Mediator.SendAsync(new DeleteTabCommand(a.Id));
        var namesAfterDelete = await NamesAsync(context);
        var restoredId = await context.Mediator.SendAsync(new RestoreTabCommand(deleted!));

        refused.Should().BeNull();
        deleted!.Items.Should().HaveCount(2);
        namesAfterDelete.Should().Equal("Stash", "b");
        (await NamesAsync(context)).Should().Equal("Stash", "a", "b");
        (await TargetsAsync(context, restoredId)).Should().Equal(files);
    }

    /// <summary>すべて外した項目は、元の位置に戻せる。戻す間に登録した項目と重なるものは動かすだけにする。</summary>
    [Fact]
    public async Task ClearTab_と_RestoreItems_で元の並びに戻る()
    {
        using var context = new StashTestContext();
        var files = new[] { context.CreateFile("a.txt"), context.CreateFile("b.txt"), context.CreateFile("c.txt") };
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, files, 0));

        var removed = await context.Mediator.SendAsync(new ClearTabCommand(StashDatabase.DefaultTabId));
        var cleared = await context.TargetsAsync();
        var added = context.CreateFile("d.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [added, files[1]], 0));
        var restored = await context.Mediator.SendAsync(new RestoreItemsCommand(StashDatabase.DefaultTabId, removed));

        removed.Should().HaveCount(3);
        cleared.Should().BeEmpty();
        restored.Should().BeTrue();
        (await context.TargetsAsync()).Should().Equal(files[0], files[1], files[2], added);
    }

    /// <summary>名前を切るときは、絵文字などの2つで 1 文字の途中では切らない。</summary>
    [Fact]
    public void Normalize_文字の途中では切らない()
    {
        var exact = new string('a', TabRows.MaxNameLength);
        var emoji = new string('a', TabRows.MaxNameLength - 1) + "😀";

        TabRows.Normalize(exact + "b").Should().Be(exact);
        TabRows.Normalize(emoji).Should().Be(new string('a', TabRows.MaxNameLength - 1));
    }

    /// <summary>最後のタブを削除してから追加しても、削除したタブの ID は使い回さない。削除したタブを戻す操作が、新しいタブに及ばない。</summary>
    [Fact]
    public async Task AddTab_消したタブの_ID_は使い回さない()
    {
        using var context = new StashTestContext();
        var old = await context.Mediator.SendAsync(new AddTabCommand("a"));
        await context.Mediator.SendAsync(new StashItemsCommand(old.Id, [context.CreateFile("a.txt")], 0));
        var removed = await context.Mediator.SendAsync(new ClearTabCommand(old.Id));
        var deleted = await context.Mediator.SendAsync(new DeleteTabCommand(old.Id));

        var added = await context.Mediator.SendAsync(new AddTabCommand("b"));
        var restoredItems = await context.Mediator.SendAsync(new RestoreItemsCommand(old.Id, removed));
        var restoredTab = await context.Mediator.SendAsync(new RestoreTabCommand(deleted!));

        added.Id.Should().BeGreaterThan(old.Id);
        restoredItems.Should().BeFalse();
        restoredTab.Should().BeGreaterThan(added.Id);
        (await TargetsAsync(context, added.Id)).Should().BeEmpty();
    }

    /// <summary>消えたタブへは戻さない。</summary>
    [Fact]
    public async Task RestoreItems_タブがなければ戻さない()
    {
        using var context = new StashTestContext();
        var tab = await context.Mediator.SendAsync(new AddTabCommand("a"));
        await context.Mediator.SendAsync(new StashItemsCommand(tab.Id, [context.CreateFile("a.txt")], 0));
        var removed = await context.Mediator.SendAsync(new ClearTabCommand(tab.Id));
        await context.Mediator.SendAsync(new DeleteTabCommand(tab.Id));

        var restored = await context.Mediator.SendAsync(new RestoreItemsCommand(tab.Id, removed));

        restored.Should().BeFalse();
    }

    /// <summary>別のタブの末尾へ動かし、元のタブを詰める。動かす先に同じ対象があれば、元から消すだけにする。</summary>
    [Fact]
    public async Task MoveItemToTab_別のタブへ動かす()
    {
        using var context = new StashTestContext();
        var tab = await context.Mediator.SendAsync(new AddTabCommand("a"));
        var files = new[] { context.CreateFile("a.txt"), context.CreateFile("b.txt"), context.CreateFile("c.txt") };
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, files, 0));
        await context.Mediator.SendAsync(new StashItemsCommand(tab.Id, [files[2]], 0));
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId));

        var moved = await context.Mediator.SendAsync(new MoveItemToTabCommand(items[0].Id, tab.Id));
        var duplicate = await context.Mediator.SendAsync(new MoveItemToTabCommand(items[2].Id, tab.Id));
        var same = await context.Mediator.SendAsync(new MoveItemToTabCommand(items[1].Id, StashDatabase.DefaultTabId));

        moved.Should().BeTrue();
        duplicate.Should().BeTrue();
        same.Should().BeFalse();
        var rest = await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId));
        rest.Select(item => (item.Target, item.Position)).Should().Equal((files[1], 0));
        (await TargetsAsync(context, tab.Id)).Should().Equal(files[2], files[0]);
    }

    /// <summary>動かす先に同じ対象があり、そちらにメモがなければ、動かす項目のメモを引き継ぐ。メモがあれば残す。</summary>
    [Fact]
    public async Task MoveItemToTab_同じ対象へメモを引き継ぐ()
    {
        using var context = new StashTestContext();
        var tab = await context.Mediator.SendAsync(new AddTabCommand("a"));
        var files = new[] { context.CreateFile("a.txt"), context.CreateFile("b.txt") };
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, files, 0));
        await context.Mediator.SendAsync(new StashItemsCommand(tab.Id, files, 0));
        var source = await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId));
        var destination = await context.Mediator.QueryAsync(new GetTabItemsQuery(tab.Id));
        await context.Mediator.SendAsync(new SetItemMemoCommand(source[0].Id, "元のメモ"));
        await context.Mediator.SendAsync(new SetItemMemoCommand(source[1].Id, "元のメモ"));
        await context.Mediator.SendAsync(new SetItemMemoCommand(destination[1].Id, "先のメモ"));

        await context.Mediator.SendAsync(new MoveItemToTabCommand(source[0].Id, tab.Id));
        await context.Mediator.SendAsync(new MoveItemToTabCommand(source[1].Id, tab.Id));

        var memos = (await context.Mediator.QueryAsync(new GetTabItemsQuery(tab.Id))).Select(item => item.Memo);
        memos.Should().Equal("元のメモ", "先のメモ");
    }

    /// <summary>登録していない対象をタブの末尾に登録する。すでにあれば登録しない。</summary>
    [Fact]
    public async Task AddToTab_なければ末尾に登録する()
    {
        using var context = new StashTestContext();
        var file = context.CreateFile("a.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [file], 0));

        var app = await context.Mediator.SendAsync(new AddToTabCommand(StashDatabase.DefaultTabId, StashItemKind.App, @"shell:AppsFolder\Test.App", "テスト"));
        var again = await context.Mediator.SendAsync(new AddToTabCommand(StashDatabase.DefaultTabId, StashItemKind.File, file.ToUpperInvariant(), "a"));
        var missingTab = await context.Mediator.SendAsync(new AddToTabCommand(999, StashItemKind.File, file, "a"));

        app.Should().BeTrue();
        again.Should().BeFalse();
        missingTab.Should().BeFalse();
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId));
        items.Select(item => (item.Kind, item.DisplayName)).Should().Equal((StashItemKind.File, "a.txt"), (StashItemKind.App, "テスト"));
    }

    /// <summary>
    /// タブの名前を並び順に読む。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>名前の一覧。</returns>
    private static async Task<List<string>> NamesAsync(StashTestContext context) =>
        (await context.Mediator.QueryAsync(new GetTabsQuery())).Select(tab => tab.Name).ToList();

    /// <summary>
    /// タブの項目の対象を並び順に読む。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="tabId">タブの ID。</param>
    /// <returns>対象の一覧。</returns>
    private static async Task<List<string>> TargetsAsync(StashTestContext context, long tabId) =>
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(tabId))).Select(item => item.Target).ToList();
}
