using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブの項目をすべて外す要求(案件が終わったときの一括片付け)。確認はしない(元に戻せるため)。
/// </summary>
/// <param name="TabId">タブの ID。</param>
public sealed record ClearTabCommand(long TabId) : ICommand<IReadOnlyList<StashItem>>;

/// <summary>
/// <see cref="ClearTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class ClearTabCommandHandler(StashDatabase database) : ICommandHandler<ClearTabCommand, IReadOnlyList<StashItem>>
{
    /// <summary>
    /// タブの項目をすべて消す。
    /// </summary>
    /// <returns>外した項目(元の位置を含む)。無ければ空。</returns>
    public ValueTask<IReadOnlyList<StashItem>> HandleAsync(ClearTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Clear(command.TabId), cancellationToken));

    /// <summary>
    /// タブの項目をすべて消す。別のスレッドで動く。
    /// </summary>
    /// <param name="tabId">タブの ID。</param>
    /// <returns>外した項目。</returns>
    private IReadOnlyList<StashItem> Clear(long tabId)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var items = StashItemRows.LoadTab(connection, transaction, tabId);
        if (items.Count == 0)
            return items;

        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM items WHERE tab_id = $tab;";
            delete.Parameters.AddWithValue("$tab", tabId);
            delete.ExecuteNonQuery();
        }

        transaction.Commit();
        return items;
    }
}
