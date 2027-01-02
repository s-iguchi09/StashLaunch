using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// すべて外す操作で外した項目を、元のタブの元の位置へ戻す要求。
/// </summary>
/// <param name="TabId">戻す先のタブの ID。</param>
/// <param name="Items">外した項目(元の位置を含む)。</param>
public sealed record RestoreItemsCommand(long TabId, IReadOnlyList<StashItem> Items) : ICommand<bool>;

/// <summary>
/// <see cref="RestoreItemsCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class RestoreItemsCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<RestoreItemsCommand, bool>
{
    /// <summary>
    /// 項目を新しい ID で登録し直し、元の位置に差し込む。同じ対象をもう登録し直していたら、それを元の位置へ動かす。
    /// </summary>
    /// <returns>戻したら <see langword="true"/>。タブが削除されていたら <see langword="false"/>。</returns>
    public ValueTask<bool> HandleAsync(RestoreItemsCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Restore(command), cancellationToken));

    /// <summary>
    /// 項目を元の位置へ戻す。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>戻したら <see langword="true"/>。</returns>
    private bool Restore(RestoreItemsCommand command)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (!TabRows.LoadAll(connection, transaction).Any(tab => tab.Id == command.TabId))
            return false;

        var items = StashItemRows.LoadTab(connection, transaction, command.TabId);
        var order = items.Select(item => item.Id).ToList();
        var now = time.GetUtcNow();

        // 元の位置の小さいものから差し込むと、後の項目の元の位置もそのまま使える
        foreach (var item in command.Items.OrderBy(item => item.Position))
        {
            var existing = items.FirstOrDefault(i => StashTarget.IsSame(i.Kind, i.Target, item.Kind, item.Target));
            var id = existing?.Id ?? StashItemRows.Insert(connection, transaction, item with { Id = 0, TabId = command.TabId }, now);
            if (existing is not null)
                StashItemRows.KeepMemo(connection, transaction, existing, item.Memo);
            order.Remove(id);
            order.Insert(Math.Clamp(item.Position, 0, order.Count), id);
        }

        StashItemRows.WriteOrder(connection, transaction, order);
        transaction.Commit();
        return true;
    }
}
