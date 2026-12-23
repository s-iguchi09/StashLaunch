using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// 消したタブを、項目ごと元の位置へ戻す要求。
/// </summary>
/// <param name="Deleted">消したタブと項目。</param>
public sealed record RestoreTabCommand(DeletedTab Deleted) : ICommand<long>;

/// <summary>
/// <see cref="RestoreTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class RestoreTabCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<RestoreTabCommand, long>
{
    /// <summary>
    /// タブを新しい ID で作り直し、元の位置に差し込んで、項目を元の並びで入れ直す。
    /// </summary>
    /// <remarks>
    /// 項目にも新しい ID を振る。消す前の表示で受け付けた操作が、戻した後の項目に効くのを防ぐため。
    /// </remarks>
    /// <returns>戻したタブの ID。</returns>
    public ValueTask<long> HandleAsync(RestoreTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Restore(command.Deleted), cancellationToken));

    /// <summary>
    /// タブと項目を戻す。別のスレッドで動く。
    /// </summary>
    /// <param name="deleted">消したタブと項目。</param>
    /// <returns>戻したタブの ID。</returns>
    private long Restore(DeletedTab deleted)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var order = TabRows.LoadAll(connection, transaction).Select(tab => tab.Id).ToList();
        var tabId = TabRows.Insert(connection, transaction, deleted.Tab.Name, order.Count);
        order.Insert(Math.Clamp(deleted.Tab.Position, 0, order.Count), tabId);
        TabRows.WriteOrder(connection, transaction, order);

        var now = time.GetUtcNow();
        foreach (var item in deleted.Items.OrderBy(item => item.Position))
            StashItemRows.Insert(connection, transaction, item with { Id = 0, TabId = tabId }, now);

        transaction.Commit();
        return tabId;
    }
}
