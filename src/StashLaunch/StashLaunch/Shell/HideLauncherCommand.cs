using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Shell;

/// <summary>
/// ウィンドウを隠す要求。
/// </summary>
public sealed record HideLauncherCommand : ICommand<Unit>;

/// <summary>
/// <see cref="HideLauncherCommand"/> を処理する。
/// </summary>
/// <param name="window">ランチャーのウィンドウ。</param>
public sealed class HideLauncherCommandHandler(ILauncherWindow window) : ICommandHandler<HideLauncherCommand, Unit>
{
    /// <summary>
    /// ランチャーのウィンドウを隠す。
    /// </summary>
    public ValueTask<Unit> HandleAsync(HideLauncherCommand command, CancellationToken cancellationToken)
    {
        window.Close();
        return ValueTask.FromResult(Unit.Default);
    }
}
