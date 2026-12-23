using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// 種類と名前の分かっている対象(「よく使う」などのタブの項目)を、タブの末尾に登録する要求。
/// </summary>
/// <remarks>
/// アプリは <see cref="StashItemsCommand"/> では種類を決められない(パスではない)ので、種類をそのまま渡す。
/// </remarks>
/// <param name="TabId">登録先のタブの ID。</param>
/// <param name="Kind">種類。</param>
/// <param name="Target">対象。</param>
/// <param name="Name">表示名。</param>
public sealed record AddToTabCommand(long TabId, StashItemKind Kind, string Target, string Name) : ICommand<bool>;

/// <summary>
/// <see cref="AddToTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class AddToTabCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<AddToTabCommand, bool>
{
    /// <summary>
    /// 登録していなければ末尾に登録する。
    /// </summary>
    /// <returns>登録したら <see langword="true"/>。すでにあるか、タブが無ければ <see langword="false"/>。</returns>
    public ValueTask<bool> HandleAsync(AddToTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Add(command), cancellationToken));

    /// <summary>
    /// 登録していなければ末尾に登録する。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>登録したら <see langword="true"/>。</returns>
    private bool Add(AddToTabCommand command)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (!TabRows.LoadAll(connection, transaction).Any(tab => tab.Id == command.TabId))
            return false;

        var items = StashItemRows.LoadTab(connection, transaction, command.TabId);
        if (items.Any(item => StashTarget.IsSame(item.Kind, item.Target, command.Kind, command.Target)))
            return false;

        StashItemRows.Insert(connection, transaction, new(0, command.TabId, command.Kind, command.Target, command.Name, items.Count), time.GetUtcNow());
        transaction.Commit();
        return true;
    }
}
