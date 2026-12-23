using R3;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブを別の位置へ動かす要求。
/// </summary>
/// <param name="TabId">動かすタブの ID。</param>
/// <param name="Position">動かした後の位置(0 から)。タブの数以上なら末尾。</param>
public sealed record ReorderTabCommand(long TabId, int Position) : ICommand<Unit>;

/// <summary>
/// <see cref="ReorderTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class ReorderTabCommandHandler(StashDatabase database) : ICommandHandler<ReorderTabCommand, Unit>
{
    /// <summary>
    /// タブを抜いて、指定の位置に差し込む。
    /// </summary>
    public ValueTask<Unit> HandleAsync(ReorderTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Reorder(command), cancellationToken));

    /// <summary>
    /// タブを指定の位置へ動かす。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>常に <see cref="Unit.Default"/>。</returns>
    private Unit Reorder(ReorderTabCommand command)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var order = TabRows.LoadAll(connection, transaction).Select(tab => tab.Id).ToList();
        if (!order.Remove(command.TabId))
            return Unit.Default;

        order.Insert(Math.Clamp(command.Position, 0, order.Count), command.TabId);
        TabRows.WriteOrder(connection, transaction, order);
        transaction.Commit();
        return Unit.Default;
    }
}
