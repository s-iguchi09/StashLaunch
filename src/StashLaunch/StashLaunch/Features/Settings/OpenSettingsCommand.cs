using R3;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shell;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面を開く要求。開いていれば前に出す。ランチャーは隠す。UI スレッドで送る。
/// </summary>
public sealed record OpenSettingsCommand : ICommand<Unit>;

/// <summary>
/// <see cref="OpenSettingsCommand"/> を処理する。
/// </summary>
/// <param name="window">設定画面。</param>
/// <param name="launcher">ランチャーのウィンドウ。</param>
public sealed class OpenSettingsCommandHandler(ISettingsWindow window, ILauncherWindow launcher) : ICommandHandler<OpenSettingsCommand, Unit>
{
    /// <summary>
    /// ランチャーを隠してから、設定画面を開く。ランチャーは最前面に出るので、
    /// 📌でロックしているときや自動で隠さない設定のときに残すと、設定画面に重なって操作できないため。
    /// </summary>
    public ValueTask<Unit> HandleAsync(OpenSettingsCommand command, CancellationToken cancellationToken)
    {
        launcher.Close();
        window.Show();
        return ValueTask.FromResult(Unit.Default);
    }
}
