using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// ファイル、フォルダ、URL を Stash に登録する要求。すでに同じタブにあるものは、指定の位置へ動かす。
/// </summary>
/// <param name="TabId">登録先のタブの ID。</param>
/// <param name="Targets">登録する対象(パスか URL)。</param>
/// <param name="Position">置く位置(0 から)。項目の数以上なら末尾に置く。</param>
public sealed record StashItemsCommand(long TabId, IReadOnlyList<string> Targets, int Position) : ICommand<int>;

/// <summary>
/// <see cref="StashItemsCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class StashItemsCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<StashItemsCommand, int>
{
    /// <summary>
    /// 登録できる対象を、指定の位置から順に置く。
    /// </summary>
    /// <returns>置いた(または動かした)項目の数。登録できない対象は数えない。</returns>
    public ValueTask<int> HandleAsync(StashItemsCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Stash(command), cancellationToken));

    /// <summary>
    /// 登録できる対象を、指定の位置から順に置く。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>置いた(または動かした)項目の数。</returns>
    private int Stash(StashItemsCommand command)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var items = StashItemRows.LoadTab(connection, transaction, command.TabId);
        var order = items.Select(item => item.Id).ToList();
        var insertAt = Math.Clamp(command.Position, 0, order.Count);
        var placed = new List<long>();

        foreach (var target in command.Targets)
        {
            if (!StashTarget.TryClassify(target, out var kind, out var name))
                continue;

            var existing = items.FirstOrDefault(item => StashTarget.IsSame(item.Kind, item.Target, kind, target));
            var id = existing?.Id
                ?? StashItemRows.Insert(connection, transaction, new(0, command.TabId, kind, target, name, order.Count), time.GetUtcNow());
            if (existing is null)
                items = [.. items, new(id, command.TabId, kind, target, name, order.Count)];
            if (!placed.Contains(id))
                placed.Add(id);
        }

        // 置く項目をいったん抜き、指定の位置にまとめて差し込む。動かす項目が前にあった分だけ位置を詰める
        insertAt -= order.Take(insertAt).Count(placed.Contains);
        order.RemoveAll(placed.Contains);
        order.InsertRange(Math.Min(insertAt, order.Count), placed);
        StashItemRows.WriteOrder(connection, transaction, order);
        transaction.Commit();
        return placed.Count;
    }
}
