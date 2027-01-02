using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.AutoTabs;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.EasyRegister;
using StashLaunch.Features.Settings;
using StashLaunch.Features.Updating;
using StashLaunch.Shared.Interop;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.IO;

namespace StashLaunch.Shell;

/// <summary>
/// 常駐を始め、ホットキー、トレイ、2つ目の起動をウィンドウの表示の切り替えにつなぐ。
/// </summary>
/// <param name="window">ランチャーのウィンドウ。</param>
/// <param name="messageWindow">通知を受け取るウィンドウ。</param>
/// <param name="hotkey">ホットキー。</param>
/// <param name="mouseSummon">画面の隅と端での呼び出し。</param>
/// <param name="inputSummon">Ctrl の2回押し、ホイールクリック、デスクトップのダブルクリックでの呼び出し。</param>
/// <param name="tray">トレイのアイコン。</param>
/// <param name="trayMenu">トレイのメニューの ViewModel。</param>
/// <param name="singleInstance">多重起動の防止。</param>
/// <param name="settings">設定。</param>
/// <param name="hotkeyFallback">前のキーへ戻したことを、開いている設定画面へ知らせるもの。</param>
/// <param name="database">Stash のデータベース。</param>
/// <param name="viewModel">ウィンドウの ViewModel。</param>
/// <param name="indexer">検索の索引を作るサービス。</param>
/// <param name="index">検索の索引。</param>
/// <param name="contextMenuPipe">右クリックメニューからの受信。</param>
/// <param name="updateOffer">利用者に更新のしかたを選んでもらう、新しい版。</param>
/// <param name="mediator">要求の送り先。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class ShellController(
    LauncherWindowService window,
    ShellMessageWindow messageWindow,
    GlobalHotkeyService hotkey,
    MouseSummonService mouseSummon,
    InputSummonService inputSummon,
    TrayIconService tray,
    TrayMenuViewModel trayMenu,
    SingleInstanceGuard singleInstance,
    SettingsStore settings,
    HotkeyFallbackNotifier hotkeyFallback,
    StashDatabase database,
    MainWindowViewModel viewModel,
    IndexerService indexer,
    AppIndex index,
    ContextMenuPipeService contextMenuPipe,
    UpdateOffer updateOffer,
    IMediator mediator,
    ILogger<ShellController> logger) : IShellIntake, IDisposable
{
    /// <summary>購読の一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>購読のうち、新しい操作を受け付けるものの一覧。終了を始めたら先にやめる。</summary>
    private DisposableBag _intake;

    /// <summary>最後に登録しようとした、選んだ項目を登録するホットキーの設定値。設定が変わったときに、登録し直すかを決めるのに使う。</summary>
    private string? _registeredStashHotkey;

    /// <summary>選んだ項目を登録するホットキーを登録できているかどうか。</summary>
    private bool _isStashHotkeyActive;

    /// <summary>エクスプローラーの選択を読んでいる途中かどうか。</summary>
    private bool _isReadingSelection;

    /// <summary>右クリックメニューを出したり外したりしている途中かどうか。</summary>
    private bool _isChangingContextMenu;

    /// <summary>最後に登録しようとしたホットキーの設定値。設定が変わったときに、登録し直すかを決めるのに使う。</summary>
    private string? _registeredHotkey;

    /// <summary>索引に使っている、検索の対象のフォルダ。設定が変わったときに、読み直すかを決めるのに使う。</summary>
    private IReadOnlyList<string> _indexFolders = [];

    /// <summary>登録できているホットキーと、その設定値。登録できていなければ <see langword="null"/>。</summary>
    private (HotkeyGesture Gesture, string Text)? _activeHotkey;

    /// <summary>
    /// 前のキーへ戻した設定を保存している途中かどうか。保存の知らせで、ホットキーを登録し直さないために使う。
    /// </summary>
    private bool _restoringHotkey;

    /// <summary>
    /// 常駐を始める。
    /// </summary>
    public void Start()
    {
        hotkey.Pressed
            .Where(action => action == HotkeyAction.Toggle)
            .Subscribe(_ => Send(new ToggleLauncherCommand()))
            .AddTo(ref _intake);

        // 選択を読む間に前面のウィンドウが変わることがあるので、押されたときのウィンドウを渡す
        hotkey.Pressed
            .Where(action => action == HotkeyAction.StashSelection)
            .Subscribe(action => _ = StashExplorerSelectionAsync(User32.GetForegroundWindow()))
            .AddTo(ref _intake);
        mouseSummon.Summoned
            .ObserveOn(SynchronizationContext.Current!)
            .Subscribe(_ => Send(new ShowLauncherCommand(SummonMethod.Mouse)))
            .AddTo(ref _intake);
        inputSummon.Summoned
            .ObserveOn(SynchronizationContext.Current!)
            .Subscribe(OnInputSummoned)
            .AddTo(ref _intake);
        trayMenu.ShowCommand.Subscribe(_ => Send(new ShowLauncherCommand())).AddTo(ref _intake);
        trayMenu.ExitCommand.Subscribe(_ => Send(new ExitApplicationCommand())).AddTo(ref _intake);
        singleInstance.ShowRequested.Subscribe(_ => Send(new ShowLauncherCommand())).AddTo(ref _intake);
        trayMenu.ToggleContextMenuCommand.Subscribe(unit => _ = ToggleContextMenuAsync()).AddTo(ref _intake);
        trayMenu.SettingsCommand.Subscribe(_ => Send(new OpenSettingsCommand())).AddTo(ref _intake);

        trayMenu.UpdateNowCommand.Subscribe(unit => _ = UpdateAsync(now: true)).AddTo(ref _intake);
        trayMenu.UpdateLaterCommand.Subscribe(unit => _ = UpdateAsync(now: false)).AddTo(ref _intake);
        trayMenu.SkipUpdateCommand.Subscribe(unit => _ = SkipUpdateAsync()).AddTo(ref _intake);
        updateOffer.Current
            .ObserveOn(SynchronizationContext.Current!)
            .Subscribe(_ => OnUpdateOffered())
            .AddTo(ref _intake);

        // 自動の更新を切ったら、見つけてあった版も勧めない
        settings.Changed
            .Where(current => !current.AutoUpdate)
            .Subscribe(_ => updateOffer.Current.Value = null)
            .AddTo(ref _intake);

        // 設定画面でホットキーを変えたら、登録し直す
        settings.Changed
            .Where(current => !_restoringHotkey
                && (current.ShowHotkey != _registeredHotkey || current.StashHotkey != _registeredStashHotkey))
            .Subscribe(ChangeHotkeys)
            .AddTo(ref _intake);

        // 表示の設定は、変えたらすぐウィンドウとグリッドに渡す。ウィンドウの大きさと位置は、次に出すときに合わせる
        settings.Changed.Subscribe(ApplyDisplaySettings).AddTo(ref _disposables);

        // 設定画面で検索の対象のフォルダを変えたら、見張り直して読み直す
        settings.Changed
            .Select(current => current.IndexFolders)
            .Where(folders => !folders.SequenceEqual(_indexFolders, StringComparer.OrdinalIgnoreCase))
            .Subscribe(folders =>
            {
                _indexFolders = folders;
                indexer.UpdateFolders(folders);
            })
            .AddTo(ref _disposables);

        // 右クリックメニューからのパスはスレッドプールで届くので、UI スレッドに移してからグリッドの待ち行列に入れる
        contextMenuPipe.Received
            .ObserveOn(SynchronizationContext.Current!)
            .Subscribe(request => _ = StashPathsAsync(request.Paths, "右クリックメニュー", request.TabId ?? StashDatabase.DefaultTabId))
            .AddTo(ref _disposables);
        contextMenuPipe.StartAccepting();

        // 右クリックメニューに並べるタブを、変わるたびに書いておく。古い一覧で上書きしないよう、1つずつ順に、そのときの一覧を読んで書く
        viewModel.Board.TabsChanged
            .SubscribeAwait(async (_, ct) => await mediator.SendAsync(new WriteContextMenuTabsCommand(), ct), AwaitOperation.Sequential)
            .AddTo(ref _disposables);

        // 索引ができたり変わったりしたら、「よく使う」と「カテゴリ」の中身も変わるので読み直す。
        // 索引の元ごとに続けて変わるので、落ち着いてから1回だけ読み直す。変わり続けるときも、10秒に1回は読み直す
        index.Changed
            .Debounce(TimeSpan.FromSeconds(2))
            .Merge(index.Changed.ThrottleLast(TimeSpan.FromSeconds(10)))
            .ObserveOn(SynchronizationContext.Current!)
            .Subscribe(_ => viewModel.Board.RefreshAutoTab())
            .AddTo(ref _disposables);

        // 2つ目の起動からの通知は、ウィンドウの用意ができるまでメッセージとして待たされるので、先に受け取り始めてよい
        singleInstance.Listen(messageWindow);

        window.Prepare();
        tray.Add();
        if (!settings.Load())
            tray.ShowWarning("設定を読み込めませんでした", "settings.json が壊れているため、初期設定で動いています。自動の更新は、設定画面で選び直すまで行いません。");
        ApplyDisplaySettings(settings.Current);
        RegisterHotkey();

        // ウィンドウを開くホットキーに、登録するほうの既定のキーを使っている利用者に、起動するたびに警告を出さないようにする
        RestoreDuplicateStashHotkey(previous: string.Empty);
        RegisterStashHotkey();
        _ = OpenDatabaseAsync();
        _indexFolders = settings.Current.IndexFolders;
        indexer.Start(_indexFolders);
        _ = PrepareContextMenuAsync();
    }

    /// <summary>
    /// Ctrl の2回押しではウィンドウの表示を切り替え、マウスの操作ではウィンドウを開く。全画面のアプリを使っている間は開かない。
    /// UI スレッドが長く塞がっていた間の操作では、後から急に出し入れしないよう、何もしない。
    /// </summary>
    /// <param name="summon">呼び出しの操作。</param>
    private void OnInputSummoned(InputSummon summon)
    {
        const int MaxDelay = 1000;
        var method = summon.Method;
        if (unchecked(Environment.TickCount - summon.Time) > MaxDelay)
        {
            logger.LogDebug("操作してから時間が経っているので、ウィンドウの表示を切り替えませんでした。{Method}", method);
            return;
        }

        // 隠すのは、全画面のアプリの上でも行う
        var hides = method == SummonMethod.DoubleTap && window.IsOpen;
        var isFullScreen = !hides
            && (FullScreenDetector.IsFullScreenAtCursor()
                || (method == SummonMethod.DoubleTap && FullScreenDetector.IsForegroundFullScreen()));
        if (isFullScreen)
        {
            logger.LogDebug("全画面のアプリを使っているので、ウィンドウを開きませんでした。{Method}", method);
            return;
        }

        if (method == SummonMethod.DoubleTap)
            Send(new ToggleLauncherCommand(method));
        else
            Send(new ShowLauncherCommand(method));
    }

    /// <summary>
    /// 表示の設定(ウィンドウの大きさと位置、キーやマウスでの呼び出し方、自動で隠すか、初期のタブ、自動のタブ)を、ウィンドウとグリッドに渡す。
    /// </summary>
    /// <param name="current">設定。</param>
    private void ApplyDisplaySettings(AppSettings current)
    {
        window.ApplySettings(current);
        mouseSummon.Apply(current);
        inputSummon.Apply(current);
        viewModel.Board.InitialTab = current.InitialTab;
        viewModel.Board.ApplyAutoTabs(current.ShowFrequentTab, current.ShowRecentTab, current.ShowCategoryTab);

        // 隠している間に初期のタブを変えたら、次に出したときにそのタブが開くよう、切り替えておく
        if (!window.IsOpen)
            viewModel.Board.ApplyInitialTab();
    }

    /// <summary>
    /// エクスプローラーかデスクトップで選んでいる項目を登録し、結果をお知らせで知らせる。
    /// </summary>
    /// <remarks>
    /// エクスプローラーが応えない間に何度押しても、溜めておいて後からまとめて動くことのないよう、読んでいる間は受け付けない。
    /// </remarks>
    /// <param name="source">ホットキーを押したときに前面だったウィンドウ。</param>
    /// <returns>知らせ終えたら完了するタスク。</returns>
    private async Task StashExplorerSelectionAsync(nint source)
    {
        if (_isReadingSelection)
            return;

        IReadOnlyList<string> paths;
        _isReadingSelection = true;
        try
        {
            paths = await mediator.QueryAsync(new GetExplorerSelectionQuery(source));
        }
        catch (OperationCanceledException)
        {
            // 終了の途中で押された
            return;
        }
        catch (Exception ex)
        {
            logger.LogError("エクスプローラーの選択を読めませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
            tray.ShowWarning("Stash に登録できませんでした", "エクスプローラーで選んでいる項目を調べられませんでした。もう一度試してください。");
            return;
        }
        finally
        {
            _isReadingSelection = false;
        }

        if (paths.Count == 0)
        {
            tray.ShowInfo("登録する項目がありません", "エクスプローラーかデスクトップで、ファイルやフォルダを選んでから押してください。");
            return;
        }

        await StashPathsAsync(paths, "ホットキー", StashDatabase.DefaultTabId);
    }

    /// <summary>
    /// ウィンドウの外で選んだ項目を登録し、結果をお知らせで知らせる。
    /// </summary>
    /// <param name="paths">選んだ項目のパス。</param>
    /// <param name="source">登録の方法の名前。ログに書く。</param>
    /// <param name="tabId">登録先のタブの ID。</param>
    /// <returns>知らせ終えたら完了するタスク。</returns>
    private async Task StashPathsAsync(IReadOnlyList<string> paths, string source, long tabId)
    {
        try
        {
            var result = await viewModel.Board.EnqueueExternalChangeAsync(
                ct => mediator.SendAsync(new StashFromContextMenuCommand(tabId, paths), ct),
                result => result.Added.Count > 0);
            logger.LogInformation(
                "{Source}から登録しました。新しく登録 {Added}件、登録済み {Existing}件、登録できない {Skipped}件",
                source,
                result.Added.Count,
                result.Existing.Count,
                result.Skipped);
            var (title, text) = ContextMenuNotice.Describe(result);
            tray.ShowInfo(title, text);
        }
        catch (Exception ex)
        {
            logger.LogError("{Source}から登録できませんでした。{Type} 0x{HResult:X8}", source, ex.GetType().Name, ex.HResult);
            tray.ShowWarning("Stash に登録できませんでした", "データベースに書き込めませんでした。詳しくはログを確かめてください。");
        }
    }

    /// <summary>
    /// アプリの更新で右クリックメニューの登録が古くなっていれば登録し直し、状態をトレイのメニューに反映する。
    /// </summary>
    /// <returns>反映し終えたら完了するタスク。</returns>
    private async Task PrepareContextMenuAsync()
    {
        try
        {
            await mediator.SendAsync(new RefreshContextMenuPackageCommand());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "右クリックメニューを登録し直せませんでした。");
        }

        await RefreshContextMenuStateAsync();
    }

    /// <summary>
    /// 右クリックメニューの状態を調べ、トレイのメニューに反映する。
    /// </summary>
    /// <returns>反映し終えたら完了するタスク。</returns>
    private async Task RefreshContextMenuStateAsync()
    {
        try
        {
            trayMenu.ContextMenuState.Value = await mediator.QueryAsync(new GetContextMenuStateQuery());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "右クリックメニューの状態を調べられませんでした。");
        }
    }

    /// <summary>
    /// 右クリックメニューの項目を出すか外し、結果をお知らせで知らせる。
    /// </summary>
    /// <returns>知らせ終えたら完了するタスク。</returns>
    private async Task ToggleContextMenuAsync()
    {
        if (_isChangingContextMenu)
            return;

        _isChangingContextMenu = true;
        try
        {
            var enable = trayMenu.ContextMenuState.Value != ContextMenuState.Enabled;
            var result = await mediator.SendAsync(new SetContextMenuEnabledCommand(enable));
            await RefreshContextMenuStateAsync();
            if (result.Succeeded)
            {
                tray.ShowInfo(
                    enable ? "右クリックメニューに表示しました" : "右クリックメニューから外しました",
                    (enable, result.IsClassicOnly) switch
                    {
                        (false, _) => "「StashLaunch に登録」は出なくなりました。",
                        (true, false) => "エクスプローラーで右クリックすると「StashLaunch に登録」が出ます。",
                        (true, true) => "エクスプローラーで右クリックし、「その他のオプションを確認」を選ぶと「StashLaunch に登録」が出ます。",
                    });
            }
            else
            {
                tray.ShowWarning(enable ? "右クリックメニューに表示できませんでした" : "右クリックメニューから外せませんでした", result.Reason);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "右クリックメニューを切り替えられませんでした。");
        }
        finally
        {
            _isChangingContextMenu = false;
        }
    }

    /// <summary>
    /// 新しい版があることをトレイのメニューに反映し、お知らせを出す。
    /// </summary>
    private void OnUpdateOffered()
    {
        // 自動更新を切るのと版が見つかるのが重なると、知らせは前後して届くことがある。届いた値ではなく、今の版を見る
        var update = updateOffer.Current.Value;
        trayMenu.NewVersion.Value = update?.Version;
        if (update is not null && settings.Current.AutoUpdate)
            tray.ShowInfo($"新しい版 {update.Version} があります", "タスクバーの右端のアイコンを右クリックすると、更新のしかたを選べます。");
    }

    /// <summary>
    /// 新しい版をダウンロードする。今すぐなら、アプリを終了して入れ替え、起動し直す。
    /// </summary>
    /// <param name="now">今すぐ入れ替えるかどうか。<see langword="false"/> なら、次に起動したときに入れ替える。</param>
    /// <returns>終了を始めるか、知らせ終えたら完了するタスク。</returns>
    private async Task UpdateAsync(bool now)
    {
        if (!trayMenu.CanUpdate.Value || trayMenu.NewVersion.Value is not { } version)
            return;

        trayMenu.CanUpdate.Value = false;
        try
        {
            tray.ShowInfo($"新しい版 {version} をダウンロードしています", now ? "終わったら、StashLaunch を起動し直します。" : "終わったらお知らせします。");
            if (!await mediator.SendAsync(new DownloadOfferedUpdateCommand(AppliesAfterExit: now)))
                tray.ShowInfo("更新を取り消しました", "ダウンロードしている間に、自動の更新がオフになりました。");
            else if (now)
                Send(new ExitApplicationCommand());
            else
                tray.ShowInfo($"新しい版 {version} をダウンロードしました", "次に起動したときに更新します。");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "新しい版に更新できませんでした。{Version}", version);
            tray.ShowWarning("更新できませんでした", "しばらくしてから、タスクバーの右端のアイコンを右クリックして、もう一度選んでください。詳しくはログを確かめてください。");
        }
        finally
        {
            trayMenu.CanUpdate.Value = true;
        }
    }

    /// <summary>
    /// 見つかった新しい版を飛ばす。飛ばすことを保存できなければ知らせる。
    /// </summary>
    /// <returns>飛ばし終えたら完了するタスク。</returns>
    private async Task SkipUpdateAsync()
    {
        try
        {
            if (!await mediator.SendAsync(new SkipOfferedUpdateCommand()))
                tray.ShowWarning("この版を飛ばせませんでした", "設定を保存できませんでした。タスクバーの右端のアイコンを右クリックして、もう一度選んでください。");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "新しい版を飛ばせませんでした。");
            tray.ShowWarning("この版を飛ばせませんでした", "タスクバーの右端のアイコンを右クリックして、もう一度選んでください。詳しくはログを確かめてください。");
        }
    }

    /// <summary>
    /// Stash のデータベースを開いて項目を読み込む。開けないときは利用者に知らせ、常駐は続ける。
    /// </summary>
    /// <remarks>
    /// 初回はネイティブの SQLite の読み込みやファイルの作成で時間がかかることがあるので、
    /// UI スレッドを止めないよう別のスレッドで開く。その間もホットキーでウィンドウは出せる。
    /// </remarks>
    /// <returns>読み込みの開始まで。</returns>
    private async Task OpenDatabaseAsync()
    {
        try
        {
            await Task.Run(database.Initialize);
            logger.LogInformation("データベースを開きました。{File}", database.File);
            await PruneLaunchLogAsync();
        }
        catch (Exception ex)
        {
            // ネイティブの SQLite が読み込めないときなども含め、知らせて常駐は続ける
            logger.LogError(ex, "データベースを開けませんでした。{File}", database.File);
            tray.ShowWarning("Stash を開けませんでした", "stash.db を開けないため、登録した項目を表示できません。詳しくはログを確かめてください。");
        }

        // 開けなかったときも読み込みを試し、失敗をグリッドに伝える。グリッドは、ウィンドウを隠すたびに読み直す
        _ = viewModel.Board.LoadAsync();
    }

    /// <summary>
    /// 保持期間を過ぎた起動の記録を消す。消せなくても常駐は続ける。
    /// </summary>
    /// <returns>消し終えたら完了するタスク。</returns>
    private async Task PruneLaunchLogAsync()
    {
        try
        {
            var removed = await mediator.SendAsync(new PruneLaunchLogCommand());
            if (removed > 0)
                logger.LogInformation("古い起動の記録を{Count}件消しました。", removed);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            logger.LogWarning(ex, "古い起動の記録を消せませんでした。");
        }
    }

    /// <summary>
    /// 変わったホットキーを登録し直す。2つのホットキーのキーを入れ替えたときも登録できるよう、選んだ項目を登録するほうを先に解除する。
    /// </summary>
    /// <param name="current">設定。</param>
    private void ChangeHotkeys(AppSettings current)
    {
        var registered = _registeredStashHotkey;
        var previous = _isStashHotkeyActive ? registered! : string.Empty;
        if (current.StashHotkey != registered)
        {
            hotkey.Unregister(HotkeyAction.StashSelection);
            _isStashHotkeyActive = false;
        }

        if (current.ShowHotkey != _registeredHotkey)
            ChangeHotkey();

        // ウィンドウを開くホットキーと重なって使えなかったものが、空いて使えるようになることがあるので、使えていなければもう一度試す
        // ウィンドウを開くホットキーを戻すときに設定を読み直すので、変わったかは今の設定で確かめ直す
        var stashChanged = settings.Current.StashHotkey != registered;
        if (stashChanged)
            RestoreDuplicateStashHotkey(previous);
        if (stashChanged || !_isStashHotkeyActive)
            RegisterStashHotkey(showFailure: stashChanged);
    }

    /// <summary>
    /// 選んだ項目を登録するホットキーが、ウィンドウを開くホットキーと同じキーに変わっていたら、設定を前のキーに戻して知らせる。
    /// </summary>
    /// <remarks>
    /// 設定画面でも同じキーは断るが、ウィンドウを開くホットキーを登録できずに前のキーへ戻したときや、設定ファイルを手で書き換えたときは、保存した後で同じになる。起動したときに、既定のキーと重なることもある。
    /// </remarks>
    /// <param name="previous">変わる前に登録できていたキー。なければ空。</param>
    private void RestoreDuplicateStashHotkey(string previous)
    {
        var text = settings.Current.StashHotkey;
        if (!HotkeyGesture.TryParse(text, out var gesture) || gesture != _activeHotkey?.Gesture)
            return;

        // 前のキーをウィンドウを開くホットキーに使ったときは、使わない設定にする
        var restored = HotkeyGesture.TryParse(previous, out var fallback) && fallback != gesture ? previous : string.Empty;
        logger.LogWarning("選んだ項目を登録するホットキーが、ウィンドウを開くホットキーと同じなので戻しました。{Hotkey}", text);
        var saved = true;
        try
        {
            _restoringHotkey = true;
            settings.Update(current => current.StashHotkey == text ? current with { StashHotkey = restored } : current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "選んだ項目を登録するホットキーの設定を戻せませんでした。");
            saved = false;
            settings.SetCurrentUnsaved(settings.Current with { StashHotkey = restored });
        }
        finally
        {
            _restoringHotkey = false;
        }

        // ウィンドウを開くホットキーの設定をファイルに戻せていないと、読み直した使えないキーが今の設定に入るので、登録しているキーに合わせる
        if (_registeredHotkey is { } shown && settings.Current.ShowHotkey != shown)
            settings.SetCurrentUnsaved(settings.Current with { ShowHotkey = shown });

        hotkeyFallback.ReportStash(text, restored);
        tray.ShowWarning(
            $"{text} を使えません",
            (restored.Length > 0
                ? $"ウィンドウを開くホットキーと同じです。選んだ項目を登録するホットキーは {restored} のままにしました。"
                : "ウィンドウを開くホットキーと同じです。選んだ項目を登録するホットキーは、使わない設定にしました。")
            + (saved ? string.Empty : "設定を保存できなかったので、起動し直すと使えなくなることがあります。設定画面で、もう一度キーを確かめてください。"));
    }

    /// <summary>
    /// 選んだ項目を登録するホットキーを登録する。空なら登録しない。登録できないときは利用者に知らせる。
    /// </summary>
    /// <param name="showFailure">登録できなかったときに知らせるかどうか。</param>
    private void RegisterStashHotkey(bool showFailure = true)
    {
        var text = settings.Current.StashHotkey;
        _registeredStashHotkey = text;
        hotkey.Unregister(HotkeyAction.StashSelection);
        _isStashHotkeyActive = false;
        if (string.IsNullOrWhiteSpace(text))
            return;

        if (!HotkeyGesture.TryParse(text, out var gesture))
        {
            logger.LogWarning("選んだ項目を登録するホットキーの書き方が正しくありません。設定値: {Hotkey}", text);
            if (showFailure)
                tray.ShowWarning("ホットキーの設定が正しくありません", $"選んだ項目を登録するホットキーを読み取れません。タスクバーの右端のアイコンを右クリックし、「設定」で「{AppSettings.DefaultStashHotkey}」のように書いてください。");
            return;
        }

        _isStashHotkeyActive = hotkey.Register(HotkeyAction.StashSelection, gesture);
        if (_isStashHotkeyActive)
        {
            logger.LogInformation("選んだ項目を登録するホットキーを登録しました。{Hotkey}", text);
            return;
        }

        logger.LogWarning("選んだ項目を登録するホットキーを登録できませんでした。{Hotkey}", text);
        if (showFailure)
        {
            tray.ShowWarning(
                $"{text} を使えません",
                gesture == _activeHotkey?.Gesture
                    ? "ウィンドウを開くホットキーと同じです。タスクバーの右端のアイコンを右クリックし、「設定」で、選んだ項目を登録するホットキーを変えてください。"
                    : "ほかのアプリが使っているようです。タスクバーの右端のアイコンを右クリックし、「設定」で、選んだ項目を登録するホットキーを変えてください。");
        }
    }

    /// <summary>
    /// 設定画面で変えたホットキーに登録し直す。新しいキーを登録できなければ、前のキーを登録し直し、設定も前のキーに戻す。
    /// 呼び出す手段を失わないようにし、設定画面を開き直したときに、使えるキーが出るようにするため。
    /// </summary>
    private void ChangeHotkey()
    {
        var previous = _activeHotkey;
        RegisterHotkey(showFailure: previous is null);
        if (_activeHotkey is not null || previous is not { } fallback)
            return;

        var failed = _registeredHotkey ?? string.Empty;
        if (!hotkey.Register(HotkeyAction.Toggle, fallback.Gesture))
        {
            ShowHotkeyFailure(failed);
            return;
        }

        _activeHotkey = fallback;
        _registeredHotkey = fallback.Text;
        logger.LogInformation("前のホットキーを登録し直しました。{Hotkey}", fallback.Text);
        try
        {
            // 戻す間に、利用者がほかのキーを保存していたら、そちらをファイルに残す。
            // そのキーは今は登録せず、次に起動したときに使う。登録されているのは前のキーのままにする
            _restoringHotkey = true;
            settings.Update(current => current.ShowHotkey == failed ? current with { ShowHotkey = fallback.Text } : current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ファイルには使えないキーが残るが、今の設定は前のキーにしておく。
            // こうすると、同じキーを入れ直したときも変更として知らされ、もう一度登録を試みる
            logger.LogWarning(ex, "ホットキーの設定を前のキーに戻せませんでした。");
            settings.SetCurrentUnsaved(settings.Current with { ShowHotkey = fallback.Text });
            hotkeyFallback.Report(failed, fallback.Text);
            tray.ShowWarning(
                $"{failed} を使えません",
                $"ほかのアプリが使っているようです。ホットキーは {fallback.Text} のままにしましたが、設定を保存できませんでした。次に起動したときは {failed} の登録を試みます。");
            return;
        }
        finally
        {
            _restoringHotkey = false;
        }

        var saved = settings.Current.ShowHotkey;

        // ファイルに残したほかのキーは次の起動で使うが、今の設定は登録している前のキーにする。
        // こうすると、設定画面には使えるキーが出て、そのキーを入れ直したときは変更として知らされ、すぐに登録を試みる
        if (saved != fallback.Text)
            settings.SetCurrentUnsaved(settings.Current with { ShowHotkey = fallback.Text });

        // 設定画面は開いたときにしか設定を読まないので、開いていれば、入力欄を登録しているキーに戻す
        hotkeyFallback.Report(failed, fallback.Text);
        tray.ShowWarning(
            $"{failed} を使えません",
            saved == fallback.Text
                ? $"ほかのアプリが使っているようです。ホットキーは {fallback.Text} のままにしました。"
                : $"ほかのアプリが使っているようです。ホットキーは {fallback.Text} のままにしました。設定ファイルの {saved} は、次に起動したときに使います。");
    }

    /// <summary>
    /// 設定のホットキーを登録する。登録できないときは利用者に知らせる。
    /// </summary>
    /// <param name="showFailure">登録できなかったときに知らせるかどうか。前のキーに戻すときは、戻した後で知らせる。</param>
    private void RegisterHotkey(bool showFailure = true)
    {
        var text = settings.Current.ShowHotkey;
        _registeredHotkey = text;
        if (!HotkeyGesture.TryParse(text, out var gesture))
        {
            logger.LogWarning("ホットキーの書き方が正しくありません。設定値: {Hotkey}", text);
            tray.ShowWarning(
                "ホットキーの設定が正しくありません",
                $"設定のホットキーを読み取れないため、初期設定の {AppSettings.DefaultShowHotkey} を使います。");
            text = AppSettings.DefaultShowHotkey;
            HotkeyGesture.TryParse(text, out gesture);
        }

        if (hotkey.Register(HotkeyAction.Toggle, gesture))
        {
            logger.LogInformation("ホットキーを登録しました。{Hotkey}", text);
            _activeHotkey = (gesture, text);
            return;
        }

        _activeHotkey = null;
        logger.LogWarning("ホットキーを登録できませんでした。{Hotkey}", text);
        if (showFailure)
            ShowHotkeyFailure(text);
    }

    /// <summary>
    /// ホットキーを登録できなかったことを、お知らせで知らせる。
    /// </summary>
    /// <param name="text">登録できなかったホットキー。</param>
    private void ShowHotkeyFailure(string text) =>
        tray.ShowWarning(
            $"{text} を使えません",
            "ほかのアプリが使っているようです。タスクバーの右端のアイコンを右クリックし、「設定」で、ホットキーを変えてください。ウィンドウは、タスクバーの右端のアイコンからも開けます。");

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
    /// 新しい操作の受け付けをやめる。受け取り終えた操作は、そのまま続ける。
    /// </summary>
    /// <returns>やめ終えたら完了するタスク。</returns>
    public async Task StopAcceptingAsync()
    {
        // 多重起動の目印は、終わるまで持ち続ける。次に起動した本体は、このウィンドウが見つからなければ、目印が空くのを待ってから始める
        messageWindow.Hide();
        _intake.Dispose();
        foreach (var action in Enum.GetValues<HotkeyAction>())
            hotkey.Unregister(action);

        // 受け取り終えたパスは、受信が止まる前に UI スレッドへ渡っている。止まるのが先に終わっていると await は順番を譲らないので、
        // 必ず譲り、渡ったパスが待ち行列に入ってから先へ進む
        await contextMenuPipe.StopAsync(CancellationToken.None);
        await Task.Yield();
    }

    /// <summary>
    /// 購読をやめる。
    /// </summary>
    public void Dispose()
    {
        _intake.Dispose();
        _disposables.Dispose();
    }
}
