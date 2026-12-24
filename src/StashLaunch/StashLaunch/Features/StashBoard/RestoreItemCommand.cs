using R3;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 外した項目を、元の位置へ戻す要求。
/// </summary>
/// <param name="Item">外したときの項目。</param>
public sealed record RestoreItemCommand(StashItem Item) : ICommand<Unit>;

/// <summary>
/// <see cref="RestoreItemCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class RestoreItemCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<RestoreItemCommand, Unit>
{
    /// <summary>
    /// 項目を新しい ID で登録し直し、元の位置に差し込む。同じ対象をもう登録し直していたら、それを元の位置へ動かす。
    /// </summary>
    /// <remarks>
    /// 元の ID は使わない。外す前の表示で受け付けた操作(解除、並べ替え、起動)が、戻した後の項目に効くのを防ぐため。
    /// </remarks>
    public ValueTask<Unit> HandleAsync(RestoreItemCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Restore(command.Item), cancellationToken));

    /// <summary>
    /// 項目を元の位置へ戻す。別のスレッドで動く。
    /// </summary>
    /// <param name="item">戻す項目。</param>
    /// <returns>常に <see cref="Unit.Default"/>。</returns>
    private Unit Restore(StashItem item)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var items = StashItemRows.LoadTab(connection, transaction, item.TabId);
        var existing = items.FirstOrDefault(i => StashTarget.IsSame(i.Kind, i.Target, item.Kind, item.Target));
        var id = existing?.Id ?? StashItemRows.Insert(connection, transaction, item with { Id = 0 }, time.GetUtcNow());

        // 登録し直していた項目にメモが無ければ、戻す項目のメモを引き継ぐ
        if (existing is not null)
            StashItemRows.KeepMemo(connection, transaction, existing, item.Memo);

        var order = items.Select(i => i.Id).Where(i => i != id).ToList();
        order.Insert(Math.Clamp(item.Position, 0, order.Count), id);
        StashItemRows.WriteOrder(connection, transaction, order);
        transaction.Commit();
        return Unit.Default;
    }
}
