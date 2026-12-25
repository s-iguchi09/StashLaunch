using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューからの登録の結果を、お知らせの文にする。
/// </summary>
public static class ContextMenuNotice
{
    /// <summary>
    /// 登録の結果を、お知らせの見出しと本文にする。
    /// </summary>
    /// <param name="result">登録の結果。</param>
    /// <returns>見出しと本文。</returns>
    public static (string Title, string Text) Describe(ContextMenuStashResult result)
    {
        if (result.Tab is not { } tab)
            return ("Stash に追加できませんでした", "選んだタブがありません。もう一度右クリックして、タブを選び直してください。");

        // 最初のタブは「Stash」、ほかのタブは名前で示す
        var place = tab.Id == StashDatabase.DefaultTabId ? "Stash " : $"「{tab.Name}」";
        var existing = result.Existing.Count > 0 ? $"{Names(result.Existing)}はすでにあります。" : string.Empty;
        var skipped = result.Skipped > 0 ? $"{result.Skipped} 件は見つからず、追加できませんでした。" : string.Empty;
        if (result.Added.Count > 0)
            return ($"{place}に追加しました", $"{Names(result.Added)}を追加しました。{existing}{skipped}");

        if (result.Existing.Count > 0)
            return ($"すでに{(tab.Id == StashDatabase.DefaultTabId ? " Stash " : place)}にあります", existing + skipped);

        return ($"{place}に追加できませんでした", "選んだ項目が見つかりませんでした。");
    }

    /// <summary>
    /// 表示名の一覧を、短い文にする。2 件目からは件数だけにする。
    /// </summary>
    /// <param name="names">表示名の一覧。</param>
    /// <returns>「a」または「a」ほか n 件。</returns>
    private static string Names(IReadOnlyList<string> names) =>
        names.Count == 1 ? $"「{names[0]}」" : $"「{names[0]}」ほか {names.Count - 1} 件";
}
