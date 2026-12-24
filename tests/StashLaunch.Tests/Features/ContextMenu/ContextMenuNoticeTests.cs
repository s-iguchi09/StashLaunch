using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューからの登録のお知らせの文のテスト。
/// </summary>
public class ContextMenuNoticeTests
{
    /// <summary>結果に合わせて、見出しと本文を決める。</summary>
    [Theory]
    [InlineData(new[] { "a.txt" }, new string[0], 0, "Stash に追加しました", "「a.txt」を追加しました。")]
    [InlineData(new[] { "a.txt", "b", "c" }, new[] { "d" }, 0, "Stash に追加しました", "「a.txt」ほか 2 件を追加しました。「d」はすでにあります。")]
    [InlineData(new[] { "a.txt" }, new string[0], 2, "Stash に追加しました", "「a.txt」を追加しました。2 件は見つからず、追加できませんでした。")]
    [InlineData(new string[0], new[] { "d", "e" }, 1, "すでに Stash にあります", "「d」ほか 1 件はすでにあります。1 件は見つからず、追加できませんでした。")]
    [InlineData(new string[0], new string[0], 2, "Stash に追加できませんでした", "選んだ項目が見つかりませんでした。")]
    public void Describe_結果に合わせて文を決める(string[] added, string[] existing, int skipped, string title, string text)
    {
        ContextMenuNotice.Describe(new(added, existing, skipped, new StashTab(StashDatabase.DefaultTabId, "Stash", 0))).Should().Be((title, text));
    }

    /// <summary>ほかのタブに入れたときは、タブの名前を出す。</summary>
    [Theory]
    [InlineData(new[] { "a.txt" }, new string[0], "「仕事」に追加しました")]
    [InlineData(new string[0], new[] { "a.txt" }, "すでに「仕事」にあります")]
    public void Describe_ほかのタブなら名前を出す(string[] added, string[] existing, string title)
    {
        ContextMenuNotice.Describe(new(added, existing, 0, new StashTab(5, "仕事", 1))).Title.Should().Be(title);
    }

    /// <summary>登録先のタブが無くなっていたら、選び直すよう伝える。</summary>
    [Fact]
    public void Describe_タブが無ければ選び直すよう伝える()
    {
        ContextMenuNotice.Describe(new([], [], 0, null)).Text.Should().Contain("選んだタブがありません");
    }
}
