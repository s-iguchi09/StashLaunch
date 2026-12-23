using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓を開く要求。開いていれば前に出す。UI スレッドで送る。
/// </summary>
public sealed record OpenSettingsCommand : ICommand<Unit>;

/// <summary>
/// <see cref="OpenSettingsCommand"/> を処理する。
/// </summary>
/// <param name="window">設定の窓。</param>
public sealed class OpenSettingsCommandHandler(ISettingsWindow window) : ICommandHandler<OpenSettingsCommand, Unit>
{
    /// <summary>
    /// 設定の窓を開く。
    /// </summary>
    public ValueTask<Unit> HandleAsync(OpenSettingsCommand command, CancellationToken cancellationToken)
    {
        window.Show();
        return ValueTask.FromResult(Unit.Default);
    }
}
