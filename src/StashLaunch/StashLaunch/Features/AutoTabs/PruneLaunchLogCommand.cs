using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.AutoTabs;

/// <summary>
/// 残す長さを過ぎた起動ログを消す要求。起動したときに 1 回送る。
/// </summary>
public sealed record PruneLaunchLogCommand : ICommand<int>;

/// <summary>
/// <see cref="PruneLaunchLogCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class PruneLaunchLogCommandHandler(StashDatabase database, TimeProvider time) : ICommandHandler<PruneLaunchLogCommand, int>
{
    /// <summary>
    /// 古い記録を消す。
    /// </summary>
    /// <returns>消した記録の数。</returns>
    public ValueTask<int> HandleAsync(PruneLaunchLogCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(Prune, cancellationToken));

    /// <summary>
    /// 古い記録を消す。別のスレッドで動く。
    /// </summary>
    /// <returns>消した記録の数。</returns>
    private int Prune()
    {
        using var connection = database.Open();
        using var delete = connection.CreateCommand();
        delete.CommandText = "DELETE FROM launch_log WHERE launched_at < $before;";
        delete.Parameters.AddWithValue("$before", (time.GetUtcNow() - LaunchLogRows.Retention).ToString("O"));
        return delete.ExecuteNonQuery();
    }
}
