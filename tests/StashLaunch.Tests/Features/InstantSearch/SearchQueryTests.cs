using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.InstantSearch;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Persistence;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Features.InstantSearch;

/// <summary>
/// 検索の候補の作り方、検索、Ctrl + P の登録と解除のテスト。
/// </summary>
public class SearchQueryTests
{
    /// <summary>タブの ID。</summary>
    private const long Tab = StashDatabase.DefaultTabId;

    /// <summary>よく起動するものと、Stash に登録したものを上にする。</summary>
    [Fact]
    public async Task Search_よく使うものと登録したものを上にする()
    {
        using var context = new StashTestContext();
        var often = new IndexEntry(StashItemKind.App, @"shell:AppsFolder\often", "メモ帳 B", "アプリ");
        var rare = new IndexEntry(StashItemKind.App, @"shell:AppsFolder\rare", "メモ帳 A", "アプリ");
        var file = context.CreateFile("メモ帳 C.txt");
        context.Index.Replace(IndexerService.AppsSource, [rare, often]);
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [file], 0));
        await context.Mediator.SendAsync(new LaunchItemCommand(often.ToStashItem()));
        await context.Mediator.SendAsync(new LaunchItemCommand(often.ToStashItem()));
        await context.Mediator.SendAsync(new LaunchItemCommand(often.ToStashItem()));
        await context.Mediator.SendAsync(new LaunchItemCommand(often.ToStashItem()));
        await context.Mediator.SendAsync(new LaunchItemCommand(often.ToStashItem()));
        await context.Mediator.SendAsync(new LaunchItemCommand(often.ToStashItem()));

        var search = await context.Mediator.QueryAsync(new GetSearchContextQuery());
        var results = await context.Mediator.QueryAsync(new SearchItemsQuery(search, "めも", 10));

        results.Select(result => result.Entry.Name).Should().Equal("メモ帳 B", "メモ帳 C.txt", "メモ帳 A");
        results[1].IsStashed.Should().BeTrue();
    }

    /// <summary>索引と Stash に同じ対象があれば、1 件にして「登録している」印を付ける。</summary>
    [Fact]
    public async Task Context_同じ対象は一件にする()
    {
        using var context = new StashTestContext();
        var file = context.CreateFile("a.txt");
        context.Index.Replace(IndexerService.DesktopSource, [new IndexEntry(StashItemKind.File, file.ToUpperInvariant(), "a", "")]);
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [file], 0));

        var search = await context.Mediator.QueryAsync(new GetSearchContextQuery());

        search.Candidates.Should().ContainSingle().Which.IsStashed.Should().BeTrue();
    }

    /// <summary>URL の起動の回数は、大文字と小文字を区別して数える。</summary>
    [Fact]
    public async Task Context_URLの回数は大文字と小文字を区別する()
    {
        using var context = new StashTestContext();
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, ["https://example.com/Docs", "https://example.com/docs"], 0));
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab));
        await context.Mediator.SendAsync(new LaunchItemCommand(items[0]));
        await context.Mediator.SendAsync(new LaunchItemCommand(items[0]));

        var search = await context.Mediator.QueryAsync(new GetSearchContextQuery());

        search.Candidates.Select(candidate => (candidate.Entry.Target, candidate.LaunchCount))
            .Should().BeEquivalentTo([("https://example.com/Docs", 2), ("https://example.com/docs", 0)]);
    }

    /// <summary>件数の上限を超えて返さない。</summary>
    [Fact]
    public async Task Search_上限の件数まで返す()
    {
        using var context = new StashTestContext();
        context.Index.Replace(IndexerService.AppsSource, Enumerable.Range(0, 30).Select(i => new IndexEntry(StashItemKind.App, $@"shell:AppsFolder\{i}", $"app {i}", "アプリ")).ToList());

        var search = await context.Mediator.QueryAsync(new GetSearchContextQuery());
        var results = await context.Mediator.QueryAsync(new SearchItemsQuery(search, "app", 20));

        results.Should().HaveCount(20);
    }

    /// <summary>Ctrl + P は、登録していなければ末尾に登録し、登録していれば外す。</summary>
    [Fact]
    public async Task ToggleStash_登録と解除を切り替える()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(Tab, [a], 0));
        var app = new IndexEntry(StashItemKind.App, @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "電卓", "アプリ");

        (await context.Mediator.SendAsync(new ToggleStashCommand(Tab, app))).IsStashed.Should().BeTrue();
        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab));
        items.Select(item => (item.Kind, item.DisplayName)).Should().Equal((StashItemKind.File, "a.txt"), (StashItemKind.App, "電卓"));

        (await context.Mediator.SendAsync(new ToggleStashCommand(Tab, app))).IsStashed.Should().BeFalse();
        (await context.TargetsAsync()).Should().Equal(a);
    }
}
