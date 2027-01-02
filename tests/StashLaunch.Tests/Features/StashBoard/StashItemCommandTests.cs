using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// 登録、外す操作、元に戻す操作、並べ替えのハンドラーのテスト。
/// </summary>
public class StashItemCommandTests
{
    /// <summary>タブの ID。</summary>
    private const long Tab = StashDatabase.DefaultTabId;

    /// <summary>指定の位置に差し込み、ほかの項目を後ろへずらす。</summary>
    [Fact]
    public async Task Stash_指定の位置に差し込む()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var c = context.CreateFile("c.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b], 0));

        var placed = await context.Mediator.SendAsync(new StashItemsCommand(Tab, [c], 1));

        placed.Should().Be(1);
        (await context.TargetsAsync()).Should().Equal(a, c, b);
    }

    /// <summary>項目の数より後ろを指定すると、末尾に置く。</summary>
    [Fact]
    public async Task Stash_範囲外は末尾に置く()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");

        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 0));
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [b], 99));

        (await context.TargetsAsync()).Should().Equal(a, b);
    }

    /// <summary>登録済みの対象を後ろのマスへ落とし直すと、グリッドの中での並べ替えと同じ位置になる。</summary>
    [Fact]
    public async Task Stash_登録済みを後ろへ落とし直す()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var c = context.CreateFile("c.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b, c], 0));

        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 2));

        (await context.TargetsAsync()).Should().Equal(b, c, a);
    }

    /// <summary>登録済みの対象は増やさず、落とした位置へ動かす。</summary>
    [Fact]
    public async Task Stash_登録済みは位置を動かす()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var c = context.CreateFile("c.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b, c], 0));

        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [c.ToUpperInvariant()], 0));

        (await context.TargetsAsync()).Should().Equal(c, a, b);
    }

    /// <summary>URL は大文字と小文字を区別し、パスは区別しない。同じ対象を2つ落としても1つにまとめる。</summary>
    [Fact]
    public async Task Stash_URL_は大文字と小文字を区別する()
    {
        using var context = new StashTestContext();
        var file = context.CreateFile("a.txt");

        var placed = await context.Mediator.SendAsync(new StashItemsCommand(Tab, ["https://example.com/Docs", "https://example.com/docs", file, file.ToUpperInvariant()], 0));

        placed.Should().Be(3);
        (await context.TargetsAsync()).Should().Equal("https://example.com/Docs", "https://example.com/docs", file);
    }

    /// <summary>種類と表示名を決めて保存する。登録できない文字列は飛ばす。</summary>
    [Fact]
    public async Task Stash_種類と表示名を保存する()
    {
        using var context = new StashTestContext();
        var folder = context.CreateFolder("案件");
        var shortcut = context.CreateFile("メモ.lnk");

        var placed = await context.Mediator.SendAsync(new StashItemsCommand(Tab, [folder, shortcut, "https://example.com/a", "相対パス", "ftp://x"], 0));

        placed.Should().Be(3);
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab));
        items.Select(item => (item.Kind, item.DisplayName)).Should().Equal(
            (StashItemKind.Folder, "案件"),
            (StashItemKind.File, "メモ"),
            (StashItemKind.Url, "example.com"));
    }

    /// <summary>外すと後ろが詰まり、元に戻すと、元の位置へ新しい ID で戻る。</summary>
    [Fact]
    public async Task Unstash_と_Restore_で元の位置に戻る()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var c = context.CreateFile("c.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b, c], 0));
        var target = (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab)))[1];

        var removed = await context.Mediator.SendAsync(new UnstashItemCommand(target.Id));
        var afterRemove = await context.TargetsAsync();
        await context.Mediator.SendAsync(new RestoreItemCommand(removed!));

        removed.Should().Be(target);
        afterRemove.Should().Equal(a, c);
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab));
        items.Select(item => item.Target).Should().Equal(a, b, c);
        items[1].Id.Should().NotBe(target.Id, "外す前に受け付けた操作が、戻した項目に効かないようにするため");
        items.Select(item => item.Position).Should().Equal(0, 1, 2);
    }

    /// <summary>外したあとに同じ対象を登録し直していたら、増やさずに元の位置へ動かす。</summary>
    [Fact]
    public async Task Restore_登録し直した対象は増やさない()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a, b], 0));
        var first = (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab)))[0];
        var removed = await context.Mediator.SendAsync(new UnstashItemCommand(first.Id));
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 5));

        await context.Mediator.SendAsync(new RestoreItemCommand(removed!));

        (await context.TargetsAsync()).Should().Equal(a, b);
    }

    /// <summary>登録し直した対象にメモがなければ、元に戻すときに外した項目のメモを引き継ぐ。</summary>
    [Fact]
    public async Task Restore_登録し直した対象にメモを引き継ぐ()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 0));
        var first = (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab))).Single();
        await context.Mediator.SendAsync(new SetItemMemoCommand(first.Id, "毎朝開く"));
        var removed = await context.Mediator.SendAsync(new UnstashItemCommand(first.Id));
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 0));

        await context.Mediator.SendAsync(new RestoreItemCommand(removed!));

        (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab))).Single().Memo.Should().Be("毎朝開く");
    }

    /// <summary>メモを上限で切るときに、絵文字などのサロゲートペアの途中では切らない。</summary>
    [Fact]
    public void Normalize_サロゲートペアの途中では切らない()
    {
        var memo = SetItemMemoCommandHandler.Normalize(new string('a', SetItemMemoCommandHandler.MaxLength - 1) + "😀");

        memo.Should().Be(new string('a', SetItemMemoCommandHandler.MaxLength - 1));
    }

    /// <summary>外した項目の ID は、後から登録した項目に使い回さない。</summary>
    [Fact]
    public async Task Unstash_した_ID_は使い回さない()
    {
        using var context = new StashTestContext();
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [context.CreateFile("a.txt")], 0));
        var first = (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab))).Single();
        await context.Mediator.SendAsync(new UnstashItemCommand(first.Id));

        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [context.CreateFile("b.txt")], 0));

        (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab))).Single().Id.Should().NotBe(first.Id);
    }

    /// <summary>存在しない項目を外しても何も起きない。</summary>
    [Fact]
    public async Task Unstash_存在しない項目は_null()
    {
        using var context = new StashTestContext();

        var removed = await context.Mediator.SendAsync(new UnstashItemCommand(12345));

        removed.Should().BeNull();
    }

    /// <summary>並べ替えで、指定の位置へ動かす。</summary>
    [Theory]
    [InlineData(0, 2, new[] { "b", "c", "a" })]
    [InlineData(2, 0, new[] { "c", "a", "b" })]
    [InlineData(1, 99, new[] { "a", "c", "b" })]
    public async Task Reorder_指定の位置へ動かす(int from, int to, string[] expected)
    {
        using var context = new StashTestContext();
        var paths = new[] { "a", "b", "c" }.ToDictionary(name => name, name => context.CreateFile(name + ".txt"));
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, paths.Values.ToList(), 0));
        var item = (await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab)))[from];

        await context.Mediator.SendAsync(new ReorderItemCommand(item.Id, to));

        (await context.TargetsAsync()).Should().Equal(expected.Select(name => paths[name]));
    }

    /// <summary>見つからないファイルとフォルダを集める。URL は調べない。</summary>
    [Fact]
    public async Task FindMissing_見つからない項目を集める()
    {
        using var context = new StashTestContext();
        var file = context.CreateFile("a.txt");
        var folder = context.CreateFolder("f");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [file, folder, "https://example.com"], 0));
        System.IO.File.Delete(file);
        System.IO.Directory.Delete(folder);
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab));

        var missing = await context.Mediator.QueryAsync(new FindMissingItemsQuery(items));

        missing.Should().BeEquivalentTo([items[0].Id, items[1].Id]);
    }
}
