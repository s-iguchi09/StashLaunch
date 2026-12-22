using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.Settings;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Shell;

/// <summary>
/// 常駐を始め、ホットキー、トレイ、2つ目の起動を窓の出し入れにつなぐ。
/// </summary>
/// <param name="window">ランチャーの窓。</param>
/// <param name="messageWindow">通知を受け取る窓。</param>
/// <param name="hotkey">ホットキー。</param>
/// <param name="tray">トレイのアイコン。</param>
/// <param name="singleInstance">多重起動の防止。</param>
/// <param name="settings">設定。</param>
/// <param name="database">Stash のデータベース。</param>
/// <param name="viewModel">窓の ViewModel。</param>
/// <param name="indexer">検索の索引を作るサービス。</param>
/// <param name="mediator">要求の送り先。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class ShellController(
    LauncherWindowService window,
    ShellMessageWindow messageWindow,
    GlobalHotkeyService hotkey,
    TrayIconService tray,
    SingleInstanceGuard singleInstance,
    SettingsStore settings,
    StashDatabase database,
    MainWindowViewModel viewModel,
    IndexerService indexer,
    IMediator mediator,
    ILogger<ShellController> logger) : IDisposable
{
    /// <summary>購読の一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 常駐を始める。
    /// </summary>
    public void Start()
    {
        hotkey.Pressed.Subscribe(_ => Send(new ToggleLauncherCommand())).AddTo(ref _disposables);
        tray.ShowRequested.Subscribe(_ => Send(new ShowLauncherCommand())).AddTo(ref _disposables);
        tray.ExitRequested.Subscribe(_ => Send(new ExitApplicationCommand())).AddTo(ref _disposables);
        singleInstance.ShowRequested.Subscribe(_ => Send(new ShowLauncherCommand())).AddTo(ref _disposables);

        // 2つ目の起動からの通知は、窓の用意ができるまでメッセージとして待たされるので、先に受け取り始めてよい
        singleInstance.Listen(messageWindow);

        window.Prepare();
        tray.Add();
        if (!settings.Load())
            tray.ShowWarning("設定を読み込めませんでした", "settings.json が壊れているため、既定の設定で動いています。");
        RegisterHotkey();
        _ = OpenDatabaseAsync();
        indexer.Start(settings.Current.IndexFolders);
    }

    /// <summary>
    /// Stash のデータベースを開いて項目を読み込む。開けないときは利用者に知らせ、常駐は続ける。
    /// </summary>
    /// <remarks>
    /// 初回はネイティブの SQLite の読み込みやファイルの作成で時間がかかることがあるので、
    /// UI スレッドを止めないよう別のスレッドで開く。その間もホットキーで窓は出せる。
    /// </remarks>
    /// <returns>読み込みの開始まで。</returns>
    private async Task OpenDatabaseAsync()
    {
        try
        {
            await Task.Run(database.Initialize);
            logger.LogInformation("データベースを開きました。{File}", database.File);
        }
        catch (Exception ex)
        {
            // ネイティブの SQLite が読み込めないときなども含め、知らせて常駐は続ける
            logger.LogError(ex, "データベースを開けませんでした。{File}", database.File);
            tray.ShowWarning("Stash を開けませんでした", "stash.db を開けないため、登録した項目を表示できません。詳しくはログを確かめてください。");
        }

        // 開けなかったときも読み込みを試し、失敗をグリッドに伝える。グリッドは、窓を隠すたびに読み直す
        _ = viewModel.Board.LoadAsync();
    }

    /// <summary>
    /// 設定のホットキーを登録する。登録できないときは利用者に知らせる。
    /// </summary>
    private void RegisterHotkey()
    {
        var text = settings.Current.ShowHotkey;
        if (!HotkeyGesture.TryParse(text, out var gesture))
        {
            logger.LogWarning("ホットキーの書き方が正しくありません。設定値: {Hotkey}", text);
            tray.ShowWarning(
                "ホットキーの設定が正しくありません",
                $"settings.json の showHotkey を読み取れないため、既定の {AppSettings.DefaultShowHotkey} を使います。");
            text = AppSettings.DefaultShowHotkey;
            HotkeyGesture.TryParse(text, out gesture);
        }

        if (hotkey.Register(gesture))
        {
            logger.LogInformation("ホットキーを登録しました。{Hotkey}", text);
            return;
        }

        logger.LogWarning("ホットキーを登録できませんでした。{Hotkey}", text);
        tray.ShowWarning(
            $"{text} を使えません",
            "ほかのアプリが使っているようです。settings.json の showHotkey を変えて起動し直してください。窓はトレイのアイコンからも出せます。");
    }

    /// <summary>
    /// 要求を送る。失敗しても常駐は続ける。
    /// </summary>
    /// <param name="command">要求。</param>
    private async void Send(ICommand<Unit> command)
    {
        try
        {
            await mediator.SendAsync(command);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "要求を処理できませんでした。{Command}", command);
        }
    }

    /// <summary>
    /// 購読をやめる。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
