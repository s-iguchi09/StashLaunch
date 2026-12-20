using R3;
using StashLaunch.Shared.Mediator;
using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// アプリを終了する要求。
/// </summary>
public sealed record ExitApplicationCommand : ICommand<Unit>;

/// <summary>
/// <see cref="ExitApplicationCommand"/> を処理する。
/// </summary>
/// <param name="application">終了するアプリケーション。</param>
public sealed class ExitApplicationCommandHandler(Application application) : ICommandHandler<ExitApplicationCommand, Unit>
{
    /// <summary>
    /// アプリを終了する。
    /// </summary>
    public ValueTask<Unit> HandleAsync(ExitApplicationCommand command, CancellationToken cancellationToken)
    {
        application.Shutdown();
        return ValueTask.FromResult(Unit.Default);
    }
}
