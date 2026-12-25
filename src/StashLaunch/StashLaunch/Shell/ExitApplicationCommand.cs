using Microsoft.Extensions.Logging;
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
/// <param name="window">ランチャーの窓。</param>
/// <param name="viewModel">ランチャーの窓の ViewModel。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class ExitApplicationCommandHandler(
    Application application,
    ILauncherWindow window,
    MainWindowViewModel viewModel,
    ILogger<ExitApplicationCommandHandler> logger) : ICommandHandler<ExitApplicationCommand, Unit>
{
    /// <summary>終わっていない変更の保存を待つ長さの上限。</summary>
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 窓を隠し、受け付けた変更の保存が終わるのを待ってから、アプリを終了する。UI スレッドで呼ぶ。
    /// </summary>
    /// <returns>終了を始めたら完了するタスク。</returns>
    public async ValueTask<Unit> HandleAsync(ExitApplicationCommand command, CancellationToken cancellationToken)
    {
        // 待っている間に、新しい操作を受け付けないようにする
        window.Close();
        if (!await viewModel.Board.WaitUntilSettledAsync(MaxWait))
            logger.LogWarning("終わっていない操作を残して終了します。");

        application.Shutdown();
        return Unit.Default;
    }
}
