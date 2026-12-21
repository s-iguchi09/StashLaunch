using R3;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 項目を、同じタブの中の別の位置へ動かす要求。
/// </summary>
/// <param name="ItemId">動かす項目の ID。</param>
/// <param name="Position">動かした後の位置(0 から)。項目の数以上なら末尾。</param>
public sealed record ReorderItemCommand(long ItemId, int Position) : ICommand<Unit>;

/// <summary>
/// <see cref="ReorderItemCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class ReorderItemCommandHandler(StashDatabase database) : ICommandHandler<ReorderItemCommand, Unit>
{
    /// <summary>
    /// 項目を抜いて、指定の位置に差し込む。
    /// </summary>
    public ValueTask<Unit> HandleAsync(ReorderItemCommand command, CancellationToken cancellationToken)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var item = StashItemRows.Find(connection, transaction, command.ItemId);
        if (item is null)
            return ValueTask.FromResult(Unit.Default);

        var order = StashItemRows.LoadTab(connection, transaction, item.TabId).Select(i => i.Id).Where(i => i != item.Id).ToList();
        order.Insert(Math.Clamp(command.Position, 0, order.Count), item.Id);
        StashItemRows.WriteOrder(connection, transaction, order);
        transaction.Commit();
        return ValueTask.FromResult(Unit.Default);
    }
}
