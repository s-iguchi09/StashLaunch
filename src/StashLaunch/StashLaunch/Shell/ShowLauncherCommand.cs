using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Shell;

/// <summary>
/// ウィンドウを開く要求。
/// </summary>
/// <param name="Method">呼び出した方法。</param>
public sealed record ShowLauncherCommand(SummonMethod Method = SummonMethod.Direct) : ICommand<Unit>;

/// <summary>
/// <see cref="ShowLauncherCommand"/> を処理する。
/// </summary>
/// <param name="window">ランチャーのウィンドウ。</param>
public sealed class ShowLauncherCommandHandler(ILauncherWindow window) : ICommandHandler<ShowLauncherCommand, Unit>
{
    /// <summary>
    /// ランチャーのウィンドウを表示する。
    /// </summary>
    public ValueTask<Unit> HandleAsync(ShowLauncherCommand command, CancellationToken cancellationToken)
    {
        window.Open(command.Method);
        return ValueTask.FromResult(Unit.Default);
    }
}
