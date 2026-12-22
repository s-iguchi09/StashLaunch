using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 項目を Stash から外す要求。確認はしない(元に戻せるため)。
/// </summary>
/// <param name="ItemId">外す項目の ID。</param>
public sealed record UnstashItemCommand(long ItemId) : ICommand<StashItem?>;

/// <summary>
/// <see cref="UnstashItemCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class UnstashItemCommandHandler(StashDatabase database) : ICommandHandler<UnstashItemCommand, StashItem?>
{
    /// <summary>
    /// 項目を消し、残りの並び順を詰める。
    /// </summary>
    /// <returns>外した項目(元の位置を含む)。無かったときは <see langword="null"/>。</returns>
    public ValueTask<StashItem?> HandleAsync(UnstashItemCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Unstash(command.ItemId), cancellationToken));

    /// <summary>
    /// 項目を外し、残りの並びを詰める。別のスレッドで動く。
    /// </summary>
    /// <param name="itemId">外す項目の ID。</param>
    /// <returns>外した項目。無ければ <see langword="null"/>。</returns>
    private StashItem? Unstash(long itemId)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var item = StashItemRows.Find(connection, transaction, itemId);
        if (item is null)
            return null;

        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM items WHERE id = $id;";
            delete.Parameters.AddWithValue("$id", item.Id);
            delete.ExecuteNonQuery();
        }

        var rest = StashItemRows.LoadTab(connection, transaction, item.TabId).Select(i => i.Id).ToList();
        StashItemRows.WriteOrder(connection, transaction, rest);
        transaction.Commit();
        return item;
    }
}
