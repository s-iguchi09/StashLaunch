using StashLaunch.Features.ContextMenu;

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
        ContextMenuNotice.Describe(new(added, existing, skipped)).Should().Be((title, text));
    }
}
