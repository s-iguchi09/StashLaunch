using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブを末尾に追加する要求。
/// </summary>
/// <param name="Name">名前。空白だけなら「タブ n」にする。</param>
public sealed record AddTabCommand(string Name) : ICommand<StashTab>;

/// <summary>
/// <see cref="AddTabCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class AddTabCommandHandler(StashDatabase database) : ICommandHandler<AddTabCommand, StashTab>
{
    /// <summary>
    /// タブを末尾に追加する。
    /// </summary>
    /// <returns>追加したタブ。</returns>
    public ValueTask<StashTab> HandleAsync(AddTabCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Add(command.Name), cancellationToken));

    /// <summary>
    /// タブを末尾に追加する。別のスレッドで動く。
    /// </summary>
    /// <param name="name">名前。</param>
    /// <returns>追加したタブ。</returns>
    private StashTab Add(string name)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var tabs = TabRows.LoadAll(connection, transaction);
        name = TabRows.Normalize(name);
        if (name.Length == 0)
            name = UniqueName(tabs);

        var id = TabRows.Insert(connection, transaction, name, tabs.Count);
        transaction.Commit();
        return new(id, name, tabs.Count);
    }

    /// <summary>
    /// ほかのタブと重ならない「タブ n」の名前を作る。
    /// </summary>
    /// <param name="tabs">今あるタブ。</param>
    /// <returns>名前。</returns>
    private static string UniqueName(IReadOnlyList<StashTab> tabs)
    {
        for (var number = tabs.Count + 1; ; number++)
        {
            var name = $"タブ {number}";
            if (!tabs.Any(tab => string.Equals(tab.Name, name, StringComparison.CurrentCultureIgnoreCase)))
                return name;
        }
    }
}
