using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブの名前を変える要求。
/// </summary>
/// <param name="TabId">タブの ID。</param>
/// <param name="Name">新しい名前。</param>
public sealed record RenameTabCommand(long TabId, string Name) : ICommand<bool>;

/// <summary>
/// <see cref="RenameTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class RenameTabCommandHandler(StashDatabase database) : ICommandHandler<RenameTabCommand, bool>
{
    /// <summary>
    /// タブの名前を変える。
    /// </summary>
    /// <returns>変えたら <see langword="true"/>。名前が空白だけか、タブが無ければ <see langword="false"/>。</returns>
    public ValueTask<bool> HandleAsync(RenameTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Rename(command), cancellationToken));

    /// <summary>
    /// タブの名前を変える。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>変えたら <see langword="true"/>。</returns>
    private bool Rename(RenameTabCommand command)
    {
        var name = TabRows.Normalize(command.Name);
        if (name.Length == 0)
            return false;

        using var connection = database.Open();
        using var update = connection.CreateCommand();
        update.CommandText = "UPDATE tabs SET name = $name WHERE id = $id;";
        update.Parameters.AddWithValue("$name", name);
        update.Parameters.AddWithValue("$id", command.TabId);
        return update.ExecuteNonQuery() > 0;
    }
}
