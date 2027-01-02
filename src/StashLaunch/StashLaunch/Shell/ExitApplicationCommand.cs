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
public sealed class ExitApplicationCommandHandler : ICommandHandler<ExitApplicationCommand, Unit>
{
    /// <summary>終わっていない変更の保存を待つ長さの上限。</summary>
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

    /// <summary>操作の入り口。</summary>
    private readonly IShellIntake _intake;

    /// <summary>ランチャーのウィンドウ。</summary>
    private readonly ILauncherWindow _window;

    /// <summary>受け付けた変更が終わるまで、指定の長さまで待つ処理。残っていれば <see langword="false"/> を返す。</summary>
    private readonly Func<TimeSpan, Task<bool>> _waitForEdits;

    /// <summary>アプリを終了する処理。</summary>
    private readonly Action _shutdown;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<ExitApplicationCommandHandler> _logger;

    /// <summary>
    /// 終了するアプリケーションを指定して初期化する。
    /// </summary>
    /// <param name="application">終了するアプリケーション。</param>
    /// <param name="intake">操作の入り口。</param>
    /// <param name="window">ランチャーのウィンドウ。</param>
    /// <param name="viewModel">ランチャーのウィンドウの ViewModel。</param>
    /// <param name="logger">ログの出力先。</param>
    public ExitApplicationCommandHandler(
        Application application,
        IShellIntake intake,
        ILauncherWindow window,
        MainWindowViewModel viewModel,
        ILogger<ExitApplicationCommandHandler> logger)
        : this(intake, window, viewModel.Board.WaitUntilSettledAsync, application.Shutdown, logger)
    {
    }

    /// <summary>
    /// 待つ処理と終了する処理を指定して初期化する。
    /// </summary>
    /// <param name="intake">操作の入り口。</param>
    /// <param name="window">ランチャーのウィンドウ。</param>
    /// <param name="waitForEdits">受け付けた変更が終わるまで待つ処理。</param>
    /// <param name="shutdown">アプリを終了する処理。</param>
    /// <param name="logger">ログの出力先。</param>
    internal ExitApplicationCommandHandler(
        IShellIntake intake,
        ILauncherWindow window,
        Func<TimeSpan, Task<bool>> waitForEdits,
        Action shutdown,
        ILogger<ExitApplicationCommandHandler> logger)
    {
        _intake = intake;
        _window = window;
        _waitForEdits = waitForEdits;
        _shutdown = shutdown;
        _logger = logger;
    }

    /// <summary>
    /// 新しい操作の受け付けをやめ、受け付けた変更の保存が終わるのを待ってから、アプリを終了する。UI スレッドで呼ぶ。
    /// </summary>
    /// <returns>終了を始めたら完了するタスク。</returns>
    public async ValueTask<Unit> HandleAsync(ExitApplicationCommand command, CancellationToken cancellationToken)
    {
        // どの手順に失敗しても、残りの手順を行い、必ず終了する
        await TryAsync("ウィンドウを隠す", () =>
        {
            _window.Close();
            return Task.CompletedTask;
        });
        await TryAsync("受け付けをやめる", _intake.StopAcceptingAsync);
        await TryAsync("保存を待つ", async () =>
        {
            if (!await _waitForEdits(MaxWait))
                _logger.LogWarning("終わっていない操作を残して終了します。");
        });

        _shutdown();
        return Unit.Default;
    }

    /// <summary>
    /// 終了の前の手順を行う。失敗したら、ログに残して続ける。
    /// </summary>
    /// <param name="name">ログに書く手順の名前。</param>
    /// <param name="step">手順。</param>
    /// <returns>手順が終わったら完了するタスク。</returns>
    private async Task TryAsync(string name, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "終了の前の手順に失敗しました。{Step}", name);
        }
    }
}
