using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索の結果を Stash に登録する要求。すでに登録していれば外す。
/// </summary>
/// <param name="TabId">タブの ID。</param>
/// <param name="Entry">検索の結果の項目。</param>
public sealed record ToggleStashCommand(long TabId, IndexEntry Entry) : ICommand<ToggleStashResult>;

/// <summary>
/// <see cref="ToggleStashCommand"/> の結果。
/// </summary>
/// <param name="IsStashed">登録したら <see langword="true"/>、外したら <see langword="false"/>。</param>
/// <param name="Removed">外した項目(元の位置とメモを含む)。元に戻すのに使う。登録したときは <see langword="null"/>。</param>
public sealed record ToggleStashResult(bool IsStashed, StashItem? Removed);

/// <summary>
/// <see cref="ToggleStashCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class ToggleStashCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<ToggleStashCommand, ToggleStashResult>
{
    /// <summary>
    /// 登録していなければ末尾に登録し、登録していれば外す。
    /// </summary>
    /// <returns>登録したかどうかと、外した項目。</returns>
    public ValueTask<ToggleStashResult> HandleAsync(ToggleStashCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Toggle(command), cancellationToken));

    /// <summary>
    /// 登録するか外す。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>登録したかどうかと、外した項目。</returns>
    private ToggleStashResult Toggle(ToggleStashCommand command)
    {
        var entry = command.Entry;
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var items = StashItemRows.LoadTab(connection, transaction, command.TabId);
        var existing = items.FirstOrDefault(item => StashTarget.IsSame(item.Kind, item.Target, entry.Kind, entry.Target));
        if (existing is null)
        {
            var id = StashItemRows.Insert(connection, transaction, new(0, command.TabId, entry.Kind, entry.Target, entry.Name, items.Count), time.GetUtcNow());
            items.Add(new(id, command.TabId, entry.Kind, entry.Target, entry.Name, items.Count));
        }
        else
        {
            using var delete = connection.CreateCommand();
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM items WHERE id = $id;";
            delete.Parameters.AddWithValue("$id", existing.Id);
            delete.ExecuteNonQuery();
            items.Remove(existing);
        }

        StashItemRows.WriteOrder(connection, transaction, items.Select(item => item.Id).ToList());
        transaction.Commit();
        return new(existing is null, existing);
    }
}
