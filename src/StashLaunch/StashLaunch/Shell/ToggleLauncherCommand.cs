using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Shell;

/// <summary>
/// ウィンドウが開いていれば隠し、隠れていれば出す要求。
/// </summary>
/// <param name="Method">呼び出した方法。</param>
public sealed record ToggleLauncherCommand(SummonMethod Method = SummonMethod.Direct) : ICommand<Unit>;

/// <summary>
/// <see cref="ToggleLauncherCommand"/> を処理する。
/// </summary>
/// <param name="window">ランチャーのウィンドウ。</param>
public sealed class ToggleLauncherCommandHandler(ILauncherWindow window) : ICommandHandler<ToggleLauncherCommand, Unit>
{
    /// <summary>
    /// ランチャーのウィンドウの表示と非表示を切り替える。
    /// </summary>
    public ValueTask<Unit> HandleAsync(ToggleLauncherCommand command, CancellationToken cancellationToken)
    {
        if (window.IsOpen)
            window.Close();
        else
            window.Open(command.Method);

        return ValueTask.FromResult(Unit.Default);
    }
}
