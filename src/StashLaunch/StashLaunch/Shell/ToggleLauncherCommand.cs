using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Shell;

/// <summary>
/// 窓が出ていれば隠し、隠れていれば出す要求。
/// </summary>
public sealed record ToggleLauncherCommand : ICommand<Unit>;

/// <summary>
/// <see cref="ToggleLauncherCommand"/> を処理する。
/// </summary>
/// <param name="window">ランチャーの窓。</param>
public sealed class ToggleLauncherCommandHandler(ILauncherWindow window) : ICommandHandler<ToggleLauncherCommand, Unit>
{
    /// <inheritdoc/>
    public ValueTask<Unit> HandleAsync(ToggleLauncherCommand command, CancellationToken cancellationToken)
    {
        if (window.IsOpen)
            window.Close();
        else
            window.Open();

        return ValueTask.FromResult(Unit.Default);
    }
}
