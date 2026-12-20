using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Shell;

/// <summary>
/// 窓を出す要求。
/// </summary>
public sealed record ShowLauncherCommand : ICommand<Unit>;

/// <summary>
/// <see cref="ShowLauncherCommand"/> を処理する。
/// </summary>
/// <param name="window">ランチャーの窓。</param>
public sealed class ShowLauncherCommandHandler(ILauncherWindow window) : ICommandHandler<ShowLauncherCommand, Unit>
{
    /// <summary>
    /// ランチャーの窓を表示する。
    /// </summary>
    public ValueTask<Unit> HandleAsync(ShowLauncherCommand command, CancellationToken cancellationToken)
    {
        window.Open();
        return ValueTask.FromResult(Unit.Default);
    }
}
