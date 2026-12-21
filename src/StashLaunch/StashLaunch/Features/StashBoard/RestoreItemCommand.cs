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
    /// 項目を元の ID で戻し、元の位置に差し込む。同じ対象をもう登録し直していたら、それを元の位置へ動かす。
    /// </summary>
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
        var id = existing?.Id;
        if (id is null)
        {
            // 元の ID が別の項目に使われていたら、新しい ID を振る
            var isIdUsed = StashItemRows.Find(connection, transaction, item.Id) is not null;
            id = StashItemRows.Insert(connection, transaction, isIdUsed ? item with { Id = 0 } : item, time.GetUtcNow());
        }

        var order = items.Select(i => i.Id).Where(i => i != id).ToList();
        order.Insert(Math.Clamp(item.Position, 0, order.Count), id.Value);
        StashItemRows.WriteOrder(connection, transaction, order);
        transaction.Commit();
        return Unit.Default;
    }
}
