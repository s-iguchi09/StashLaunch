using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// 消したタブと、そこにあった項目。元に戻すのに使う。
/// </summary>
/// <param name="Tab">消したタブ(元の位置を含む)。</param>
/// <param name="Items">タブにあった項目(元の位置を含む)。</param>
public sealed record DeletedTab(StashTab Tab, IReadOnlyList<StashItem> Items);

/// <summary>
/// タブを、そこにある項目ごと消す要求。最初からある「Stash」タブは消さない。
/// </summary>
/// <param name="TabId">消すタブの ID。</param>
public sealed record DeleteTabCommand(long TabId) : ICommand<DeletedTab?>;

/// <summary>
/// <see cref="DeleteTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class DeleteTabCommandHandler(StashDatabase database) : ICommandHandler<DeleteTabCommand, DeletedTab?>
{
    /// <summary>
    /// タブと項目を消し、残りのタブの並び順を詰める。
    /// </summary>
    /// <returns>消したタブと項目。「Stash」タブか、タブが無ければ <see langword="null"/>。</returns>
    public ValueTask<DeletedTab?> HandleAsync(DeleteTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Delete(command.TabId), cancellationToken));

    /// <summary>
    /// タブと項目を消す。別のスレッドで動く。
    /// </summary>
    /// <param name="tabId">タブの ID。</param>
    /// <returns>消したタブと項目。</returns>
    private DeletedTab? Delete(long tabId)
    {
        // 右クリックメニューや検索からの登録先なので、最初のタブは残す
        if (tabId == StashDatabase.DefaultTabId)
            return null;

        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var tabs = TabRows.LoadAll(connection, transaction);
        var tab = tabs.FirstOrDefault(tab => tab.Id == tabId);
        if (tab is null)
            return null;

        var items = StashItemRows.LoadTab(connection, transaction, tabId);
        using (var delete = connection.CreateCommand())
        {
            // 項目は外部キーの ON DELETE CASCADE で一緒に消える
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM tabs WHERE id = $id;";
            delete.Parameters.AddWithValue("$id", tabId);
            delete.ExecuteNonQuery();
        }

        TabRows.WriteOrder(connection, transaction, tabs.Where(t => t.Id != tabId).Select(t => t.Id).ToList());
        transaction.Commit();
        return new(tab, items);
    }
}
