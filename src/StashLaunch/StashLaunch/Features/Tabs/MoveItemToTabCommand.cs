using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// 項目を別のタブの末尾へ動かす要求。動かす先に同じ対象があれば、元のタブから外すだけにする。
/// </summary>
/// <param name="ItemId">動かす項目の ID。</param>
/// <param name="TabId">動かす先のタブの ID。</param>
public sealed record MoveItemToTabCommand(long ItemId, long TabId) : ICommand<bool>;

/// <summary>
/// <see cref="MoveItemToTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class MoveItemToTabCommandHandler(StashDatabase database) : ICommandHandler<MoveItemToTabCommand, bool>
{
    /// <summary>
    /// 項目を別のタブへ動かし、両方のタブの並び順を整える。
    /// </summary>
    /// <returns>動かしたら <see langword="true"/>。項目かタブが無いか、同じタブなら <see langword="false"/>。</returns>
    public ValueTask<bool> HandleAsync(MoveItemToTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Move(command), cancellationToken));

    /// <summary>
    /// 項目を別のタブへ動かす。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>動かしたら <see langword="true"/>。</returns>
    private bool Move(MoveItemToTabCommand command)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var item = StashItemRows.Find(connection, transaction, command.ItemId);
        if (item is null || item.TabId == command.TabId || !TabRows.LoadAll(connection, transaction).Any(tab => tab.Id == command.TabId))
            return false;

        var destination = StashItemRows.LoadTab(connection, transaction, command.TabId);
        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            if (destination.FirstOrDefault(i => StashTarget.IsSame(i.Kind, i.Target, item.Kind, item.Target)) is { } same)
            {
                // 同じ対象が 1 つのタブに 2 つ並ばないよう、動かす先にあるものを残す。動かす項目のメモは、残すものにメモが無ければ引き継ぐ
                StashItemRows.KeepMemo(connection, transaction, same, item.Memo);
                update.CommandText = "DELETE FROM items WHERE id = $id;";
            }
            else
            {
                update.CommandText = "UPDATE items SET tab_id = $tab, position = $position WHERE id = $id;";
                update.Parameters.AddWithValue("$tab", command.TabId);
                update.Parameters.AddWithValue("$position", destination.Count);
            }

            update.Parameters.AddWithValue("$id", item.Id);
            update.ExecuteNonQuery();
        }

        StashItemRows.WriteOrder(connection, transaction, StashItemRows.LoadTab(connection, transaction, item.TabId).Select(i => i.Id).ToList());
        transaction.Commit();
        return true;
    }
}
