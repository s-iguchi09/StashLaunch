using R3;
using StashLaunch.Features.About;
using StashLaunch.Features.Startup;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shell;
using System.Collections.ObjectModel;
using System.Reflection;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面の ViewModel。変えた値はすぐに保存し、設定を使う所へ反映する。
/// </summary>
public sealed class SettingsViewModel : IDisposable
{
    /// <summary>値を書き終えたとみなすまで待つ長さ。打っている途中の文字で保存しないため。</summary>
    private static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(600);

    /// <summary>要求の送り先。</summary>
    private readonly IMediator _mediator;

    /// <summary>フォルダを選ばせるダイアログ。</summary>
    private readonly IFolderPicker _folderPicker;

    /// <summary>設定の変え方の通知元。変えた順に1つずつ保存する。</summary>
    private readonly Subject<Func<AppSettings, AppSettings>> _changes = new();

    /// <summary>保存を待っている変更の数。</summary>
    private int _pendingSaves;

    /// <summary>保存を待っている変更がなくなったときに完了する。<see cref="FlushAsync"/> で待つのに使う。</summary>
    private TaskCompletionSource? _idle;

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 今の設定を読んで初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="folderPicker">フォルダを選ばせるダイアログ。</param>
    /// <param name="hotkeyFallback">入れたホットキーを登録できず、前のキーへ戻したことの知らせ。</param>
    public SettingsViewModel(IMediator mediator, IFolderPicker folderPicker, HotkeyFallbackNotifier hotkeyFallback)
    {
        _mediator = mediator;
        _folderPicker = folderPicker;
        _changes.AddTo(ref _disposables);
        _changes
            .SubscribeAwait(
                async (change, ct) =>
                {
                    try
                    {
                        await SaveAsync(change, ct);
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref _pendingSaves) == 0)
                            _idle?.TrySetResult();
                    }
                },
                AwaitOperation.Sequential)
            .AddTo(ref _disposables);

        var current = mediator.QueryAsync(new GetSettingsQuery()).GetAwaiter().GetResult();

        ShowHotkey = new BindableReactiveProperty<string>(current.ShowHotkey).AddTo(ref _disposables);
        HotkeyError = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        ShowHotkey
            .Skip(1)
            .Where(_ => !_showingFallback)
            .Do(_ => _inputVersion++)
            .Select(text => (Text: text, Version: _inputVersion))
            .Debounce(TypingDelay)
            .ObserveOnCurrentSynchronizationContext()
            .Subscribe(input => OnHotkeyTyped(input.Text, input.Version))
            .AddTo(ref _disposables);

        // 読み取れない設定のときは、本体が既定のキーを使っている
        _acceptedShowHotkey = HotkeyGesture.TryParse(current.ShowHotkey, out _) ? current.ShowHotkey : AppSettings.DefaultShowHotkey;
        _acceptedStashHotkey = current.StashHotkey;
        _handledStashText = current.StashHotkey.Trim();
        StashHotkey = new BindableReactiveProperty<string>(current.StashHotkey).AddTo(ref _disposables);
        StashHotkeyError = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        StashHotkey
            .Skip(1)
            .Debounce(TypingDelay)
            .ObserveOnCurrentSynchronizationContext()
            .Subscribe(_ => OnStashHotkeyTyped())
            .AddTo(ref _disposables);

        Layout = Bind(current.Layout, (settings, value) => settings with { Layout = value });
        Columns = Bind(current.Columns, (settings, value) => settings with { Columns = value });
        Rows = Bind(current.Rows, (settings, value) => settings with { Rows = value });
        TileSize = Bind(current.TileSize, (settings, value) => settings with { TileSize = value });
        ShowLabels = Bind(current.ShowLabels, (settings, value) => settings with { ShowLabels = value });
        InitialTab = Bind(current.InitialTab, (settings, value) => settings with { InitialTab = value });
        WindowPosition = Bind(current.WindowPosition, (settings, value) => settings with { WindowPosition = value });
        SummonByDoubleTap = Bind(current.SummonByDoubleTap, (settings, value) => settings with { SummonByDoubleTap = value });
        SummonByWheelClick = Bind(current.SummonByWheelClick, (settings, value) => settings with { SummonByWheelClick = value });
        SummonByDesktopDoubleClick = Bind(
            current.SummonByDesktopDoubleClick,
            (settings, value) => settings with { SummonByDesktopDoubleClick = value });
        SummonByMouse = Bind(current.SummonByMouse, (settings, value) => settings with { SummonByMouse = value });
        SummonPlaces =
        [
            CreateSummonPlace(current, ScreenPlace.TopLeft, "左上の隅", 0, 0),
            CreateSummonPlace(current, ScreenPlace.Top, "上の端", 0, 1),
            CreateSummonPlace(current, ScreenPlace.TopRight, "右上の隅", 0, 2),
            CreateSummonPlace(current, ScreenPlace.Left, "左の端", 1, 0),
            CreateSummonPlace(current, ScreenPlace.Right, "右の端", 1, 2),
            CreateSummonPlace(current, ScreenPlace.BottomLeft, "左下の隅", 2, 0),
            CreateSummonPlace(current, ScreenPlace.Bottom, "下の端", 2, 1),
            CreateSummonPlace(current, ScreenPlace.BottomRight, "右下の隅", 2, 2),
        ];
        // 切ったことを保存できず、戻したときにまとめて保存すると、切ったことが残らない。どちらに変えたときも、前に選んだ更新を取り消す
        AutoUpdate = Bind(current.AutoUpdate, (settings, value) => settings with { AutoUpdate = value, ApprovedVersion = null });
        AutoHide = Bind(current.AutoHide, (settings, value) => settings with { AutoHide = value });
        DetectClipboard = Bind(current.DetectClipboard, (settings, value) => settings with { DetectClipboard = value });
        ShowFrequentTab = Bind(current.ShowFrequentTab, (settings, value) => settings with { ShowFrequentTab = value });
        ShowRecentTab = Bind(current.ShowRecentTab, (settings, value) => settings with { ShowRecentTab = value });
        ShowCategoryTab = Bind(current.ShowCategoryTab, (settings, value) => settings with { ShowCategoryTab = value });

        // Windows の起動時に始めるかは、settings.json ではなく Windows の登録を正とする
        var startup = mediator.QueryAsync(new GetStartupStateQuery()).GetAwaiter().GetResult();
        StartsWithWindows = new BindableReactiveProperty<bool>(startup == StartupState.Enabled).AddTo(ref _disposables);
        StartupMessage = new BindableReactiveProperty<string>(
            startup == StartupState.Blocked ? SetStartupEnabledCommandHandler.BlockedMessage : string.Empty).AddTo(ref _disposables);
        StartsWithWindows
            .Skip(1)
            .Where(_ => !_revertingStartup)
            .SubscribeAwait(SetStartupAsync, AwaitOperation.Sequential)
            .AddTo(ref _disposables);

        IndexFolders = new ObservableCollection<string>(current.IndexFolders);
        AddFolderCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        AddFolderCommand.Subscribe(_ => AddFolder()).AddTo(ref _disposables);
        RemoveFolderCommand = new ReactiveCommand<string>().AddTo(ref _disposables);
        RemoveFolderCommand.Subscribe(RemoveFolder).AddTo(ref _disposables);

        // 長い文章なので、初めて開いたときに読む
        ShowsLicenses = new BindableReactiveProperty<bool>(false).AddTo(ref _disposables);
        Licenses = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        ShowsLicenses
            .Where(shows => shows)
            .Take(1)
            .SubscribeAwait(async (_, ct) => Licenses.Value = await mediator.QueryAsync(new GetThirdPartyNoticesQuery(), ct))
            .AddTo(ref _disposables);

        hotkeyFallback.FellBack
            .ObserveOnCurrentSynchronizationContext()
            .Subscribe(ShowFallback)
            .AddTo(ref _disposables);
        hotkeyFallback.StashFellBack
            .ObserveOnCurrentSynchronizationContext()
            .Subscribe(ShowStashFallback)
            .AddTo(ref _disposables);
    }

    /// <summary>表示形式の選択肢。</summary>
    public IReadOnlyList<SettingsChoice<BoardLayout>> LayoutChoices { get; } =
    [
        new(BoardLayout.Grid, "グリッド"),
        new(BoardLayout.List, "縦型のリスト"),
    ];

    /// <summary>列数の選択肢。</summary>
    public IReadOnlyList<int> ColumnChoices { get; } =
        Enumerable.Range(AppSettings.MinColumns, AppSettings.MaxColumns - AppSettings.MinColumns + 1).ToList();

    /// <summary>行数の選択肢。</summary>
    public IReadOnlyList<int> RowChoices { get; } =
        Enumerable.Range(AppSettings.MinRows, AppSettings.MaxRows - AppSettings.MinRows + 1).ToList();

    /// <summary>マスの大きさの選択肢。</summary>
    public IReadOnlyList<SettingsChoice<TileSize>> TileSizeChoices { get; } =
    [
        new(Settings.TileSize.Small, "小"),
        new(Settings.TileSize.Medium, "中"),
        new(Settings.TileSize.Large, "大"),
    ];

    /// <summary>初期タブの選択肢。</summary>
    public IReadOnlyList<SettingsChoice<InitialTab>> InitialTabChoices { get; } =
    [
        new(Settings.InitialTab.FirstTab, "最初のタブ"),
        new(Settings.InitialTab.Frequent, "よく使う"),
        new(Settings.InitialTab.LastOpened, "前に開いていたタブ"),
    ];

    /// <summary>ウィンドウを開く位置の選択肢。</summary>
    public IReadOnlyList<SettingsChoice<WindowPosition>> WindowPositionChoices { get; } =
    [
        new(Settings.WindowPosition.CursorMonitorCenter, "カーソルのある画面の中央"),
        new(Settings.WindowPosition.PrimaryMonitorCenter, "メインの画面の中央"),
        new(Settings.WindowPosition.NearCursor, "カーソルの近く"),
    ];

    /// <summary>ウィンドウを開くホットキー。「Ctrl+Alt+S」のように書く。</summary>
    public BindableReactiveProperty<string> ShowHotkey { get; }

    /// <summary>ホットキーの書き方が正しくないときのお知らせ。正しければ空。</summary>
    public BindableReactiveProperty<string> HotkeyError { get; }

    /// <summary>エクスプローラーで選んでいる項目を登録するホットキー。空なら使わない。</summary>
    public BindableReactiveProperty<string> StashHotkey { get; }

    /// <summary>登録するホットキーを使えないときのお知らせ。使えれば空。</summary>
    public BindableReactiveProperty<string> StashHotkeyError { get; }

    /// <summary>保存できなかったときなどのお知らせ。なければ空。</summary>
    public BindableReactiveProperty<string> Message { get; }

    /// <summary>表示形式。</summary>
    public BindableReactiveProperty<BoardLayout> Layout { get; }

    /// <summary>列数。</summary>
    public BindableReactiveProperty<int> Columns { get; }

    /// <summary>行数。</summary>
    public BindableReactiveProperty<int> Rows { get; }

    /// <summary>マスの大きさ。</summary>
    public BindableReactiveProperty<TileSize> TileSize { get; }

    /// <summary>マスの下に名前を出すかどうか。</summary>
    public BindableReactiveProperty<bool> ShowLabels { get; }

    /// <summary>ウィンドウを開いたときに開くタブ。</summary>
    public BindableReactiveProperty<InitialTab> InitialTab { get; }

    /// <summary>ウィンドウを開く位置。</summary>
    public BindableReactiveProperty<WindowPosition> WindowPosition { get; }

    /// <summary>Ctrl を続けて2回押したらウィンドウの表示を切り替えるかどうか。</summary>
    public BindableReactiveProperty<bool> SummonByDoubleTap { get; }

    /// <summary>ホイールをクリックしたらウィンドウを開くかどうか。</summary>
    public BindableReactiveProperty<bool> SummonByWheelClick { get; }

    /// <summary>デスクトップの何もない所をダブルクリックしたらウィンドウを開くかどうか。</summary>
    public BindableReactiveProperty<bool> SummonByDesktopDoubleClick { get; }

    /// <summary>カーソルを画面の隅や端で止めたらウィンドウを開くかどうか。</summary>
    public BindableReactiveProperty<bool> SummonByMouse { get; }

    /// <summary>ウィンドウを開く隅と端の選択肢。</summary>
    public IReadOnlyList<SummonPlaceChoice> SummonPlaces { get; }

    /// <summary>ほかのウィンドウを選んだら自動で隠すかどうか。</summary>
    public BindableReactiveProperty<bool> AutoHide { get; }

    /// <summary>コピーした項目を登録するボタンを出すかどうか。</summary>
    public BindableReactiveProperty<bool> DetectClipboard { get; }

    /// <summary>「よく使う」のタブを出すかどうか。</summary>
    public BindableReactiveProperty<bool> ShowFrequentTab { get; }

    /// <summary>「履歴」のタブを出すかどうか。</summary>
    public BindableReactiveProperty<bool> ShowRecentTab { get; }

    /// <summary>「カテゴリ」のタブを出すかどうか。</summary>
    public BindableReactiveProperty<bool> ShowCategoryTab { get; }

    /// <summary>Windows の起動時に始めるかどうか。</summary>
    public BindableReactiveProperty<bool> StartsWithWindows { get; }

    /// <summary>Windows の起動時に始める設定を変えられなかったときのお知らせ。なければ空。</summary>
    public BindableReactiveProperty<string> StartupMessage { get; }

    /// <summary>新しい版を自動で確かめ、更新するかどうか。</summary>
    public BindableReactiveProperty<bool> AutoUpdate { get; }

    /// <summary>アプリの名前と版。</summary>
    public string VersionText { get; } = $"StashLaunch {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3)}";

    /// <summary>StashLaunch の著作権表示。csproj の Copyright を使う。</summary>
    public string CopyrightText { get; } = typeof(SettingsViewModel).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    /// <summary>StashLaunch と、使っているライブラリのライセンスを開いているかどうか。</summary>
    public BindableReactiveProperty<bool> ShowsLicenses { get; }

    /// <summary>StashLaunch と、使っているライブラリのライセンス。初めて開くまでは空。</summary>
    public BindableReactiveProperty<string> Licenses { get; }

    /// <summary>検索の対象にするフォルダ。</summary>
    public ObservableCollection<string> IndexFolders { get; }

    /// <summary>検索の対象にするフォルダを選んで追加するコマンド。</summary>
    public ReactiveCommand<Unit> AddFolderCommand { get; }

    /// <summary>検索の対象からフォルダを外すコマンド。</summary>
    public ReactiveCommand<string> RemoveFolderCommand { get; }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();

    /// <summary>
    /// 値を変えたらすぐ保存するプロパティを作る。
    /// </summary>
    /// <typeparam name="T">値の型。</typeparam>
    /// <param name="initial">今の設定の値。</param>
    /// <param name="apply">設定に値を入れる処理。</param>
    /// <returns>プロパティ。</returns>
    private BindableReactiveProperty<T> Bind<T>(T initial, Func<AppSettings, T, AppSettings> apply)
    {
        var property = new BindableReactiveProperty<T>(initial).AddTo(ref _disposables);
        property
            .Skip(1)
            .Subscribe(value => Enqueue(settings => apply(settings, value)))
            .AddTo(ref _disposables);
        return property;
    }

    /// <summary>変えられなかったので、チェックを元に戻している途中かどうか。この間の変化は、利用者の操作として扱わない。</summary>
    private bool _revertingStartup;

    /// <summary>
    /// Windows の起動時に始めるかを変える。変えられなければ理由を知らせ、チェックを元に戻す。
    /// </summary>
    /// <param name="enabled">始めるかどうか。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>終わったら完了するタスク。</returns>
    private async ValueTask SetStartupAsync(bool enabled, CancellationToken cancellationToken)
    {
        var result = await _mediator.SendAsync(new SetStartupEnabledCommand(enabled), cancellationToken);
        if (!result.Succeeded)
        {
            _revertingStartup = true;
            try
            {
                StartsWithWindows.Value = !enabled;
            }
            finally
            {
                _revertingStartup = false;
            }
        }

        StartupMessage.Value = result.Reason;
    }

    /// <summary>
    /// ウィンドウを開く隅か端の選択肢を作る。選ぶか外したら、すぐ保存する。
    /// </summary>
    /// <param name="current">今の設定。</param>
    /// <param name="place">隅か端。</param>
    /// <param name="label">名前。</param>
    /// <param name="row">並べる行。</param>
    /// <param name="column">並べる列。</param>
    /// <returns>選択肢。</returns>
    private SummonPlaceChoice CreateSummonPlace(AppSettings current, ScreenPlace place, string label, int row, int column) =>
        new(label, row, column, Bind(
            current.SummonPlaces.Contains(place),
            (settings, value) => settings with
            {
                SummonPlaces = value
                    ? [.. settings.SummonPlaces, place]
                    : settings.SummonPlaces.Where(other => other != place).ToList(),
            }));

    /// <summary>
    /// ホットキーの入力欄を書き換えた回数。同じ文字に打ち直したときも、新しい入力として数える。
    /// </summary>
    private int _inputVersion;

    /// <summary>
    /// 最後に保存を試みたときの <see cref="_inputVersion"/>。登録できずに前のキーへ戻されたキーを、ウィンドウを閉じるときに保存し直さないために使う。
    /// </summary>
    private int _handledVersion;

    /// <summary>
    /// 保存できなかった変更。次に保存するときに、新しい変更より先に当て直す。
    /// ほかの項目の保存ができても、この変更が保存されるまでは、保存できなかったことを知らせ続けるために使う。
    /// </summary>
    private readonly List<Func<AppSettings, AppSettings>> _unsavedChanges = [];

    /// <summary>
    /// 最後に保存を試みたホットキー。前のキーへ戻した知らせが、それより後に入れたキーのものでないかを確かめるのに使う。
    /// </summary>
    private string _handledText = string.Empty;

    /// <summary>
    /// 前のキーへ戻したことを入力欄に出している途中かどうか。この間に書き換えた入力欄は、利用者の入力として扱わず、保存しない。
    /// </summary>
    private bool _showingFallback;

    /// <summary>最後に受け付けた、ウィンドウを開くホットキー。登録するホットキーと同じキーを受け付けないために使う。</summary>
    private string _acceptedShowHotkey;

    /// <summary>最後に受け付けた、登録するホットキー。ウィンドウを開くホットキーと同じキーを受け付けないために使う。</summary>
    private string _acceptedStashHotkey;

    /// <summary>最後に確かめた、登録するホットキー。まだ確かめていない入力があるかを見分けるのに使う。</summary>
    private string? _handledStashText;

    /// <summary>ウィンドウを開くホットキーの入力を、登録するホットキーと同じなので受け付けなかったかどうか。</summary>
    private bool _isShowHotkeyDuplicate;

    /// <summary>登録するホットキーの入力を、ウィンドウを開くホットキーと同じなので受け付けなかったかどうか。</summary>
    private bool _isStashHotkeyDuplicate;

    /// <summary>
    /// 入れたホットキーを登録できず、前のキーへ戻したことを知らせ、入力欄を登録しているキーに戻す。
    /// 戻した後に利用者が打ち直していれば、その入力を消さないよう、入力欄はそのままにする。
    /// 知らせが届く前に、ほかのキーの保存を試みていたら、そのキーを上書きしないよう、何もしない。
    /// </summary>
    /// <param name="fallback">登録できなかったキーと、登録し直した前のキー。</param>
    private void ShowFallback(HotkeyFallback fallback)
    {
        // 後から断った入力があっても、受け付けたキーが戻ったことは覚えておく
        if (fallback.Failed == _acceptedShowHotkey)
            _acceptedShowHotkey = fallback.Restored;
        if (fallback.Failed != _handledText)
            return;

        HotkeyError.Value = $"{fallback.Failed} はほかのアプリが使っているようです。{fallback.Restored} のままにしました。";
        if (_handledVersion != _inputVersion)
            return;

        _showingFallback = true;
        try
        {
            ShowHotkey.Value = fallback.Restored;
        }
        finally
        {
            _showingFallback = false;
        }
    }

    /// <summary>
    /// 入力の後の待ち時間を待たずに、まだ保存を試みていないホットキーを確かめて保存し、保存を待っている変更がなくなるまで待つ。ウィンドウを閉じるときに呼ぶ。
    /// </summary>
    /// <returns>変更をすべて保存できたか、保存するものがなければ <see langword="true"/>。保存できていない変更が残っていれば <see langword="false"/>。</returns>
    public async Task<bool> FlushAsync()
    {
        if (_handledVersion != _inputVersion)
            OnHotkeyTyped(ShowHotkey.Value, _inputVersion);
        OnStashHotkeyTyped();

        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _idle = idle;
        if (Volatile.Read(ref _pendingSaves) > 0)
            await idle.Task;
        return _unsavedChanges.Count == 0;
    }

    /// <summary>
    /// 変更を、保存の順番待ちに入れる。
    /// </summary>
    /// <param name="change">設定に変更を入れる処理。</param>
    private void Enqueue(Func<AppSettings, AppSettings> change)
    {
        Interlocked.Increment(ref _pendingSaves);
        _changes.OnNext(change);
    }

    /// <summary>
    /// 打ち終えたホットキーの書き方を確かめ、正しければ保存する。正しくなければお知らせを出し、保存しない。
    /// </summary>
    /// <param name="text">ホットキー。</param>
    /// <param name="version">この入力をしたときの、入力欄を書き換えた回数。</param>
    private void OnHotkeyTyped(string text, int version)
    {
        var hotkey = text.Trim();
        _handledVersion = version;
        _handledText = hotkey;
        _isShowHotkeyDuplicate = false;
        if (!HotkeyGesture.TryParse(text, out _))
        {
            HotkeyError.Value = "「Ctrl+Alt+S」のように、修飾キーとキーを + でつないで書いてください。";
            return;
        }

        if (IsSameHotkey(hotkey, _acceptedStashHotkey))
        {
            _isShowHotkeyDuplicate = true;
            HotkeyError.Value = "選んだ項目を登録するホットキーと同じです。先にそちらを変えるか、別のキーにしてください。";
            return;
        }

        HotkeyError.Value = string.Empty;
        _acceptedShowHotkey = hotkey;
        Enqueue(settings => settings with { ShowHotkey = hotkey });

        // 同じキーなので受け付けなかった入力が、もう一方の欄に残っていれば、使えるようになったかを確かめ直す
        if (_isStashHotkeyDuplicate && StashHotkey.Value.Trim() == _handledStashText)
        {
            _handledStashText = null;
            OnStashHotkeyTyped();
        }
    }

    /// <summary>
    /// 打ち終えた、登録するホットキーを確かめ、使えれば保存する。空なら、使わない設定として保存する。使えなければお知らせを出し、保存しない。
    /// 前に確かめた入力のままなら、何もしない。
    /// </summary>
    private void OnStashHotkeyTyped()
    {
        var hotkey = StashHotkey.Value.Trim();
        if (hotkey == _handledStashText)
            return;

        _handledStashText = hotkey;
        _isStashHotkeyDuplicate = false;
        if (hotkey.Length > 0 && !HotkeyGesture.TryParse(hotkey, out _))
        {
            StashHotkeyError.Value = "「Ctrl+Alt+P」のように、修飾キーとキーを + でつないで書いてください。使わないときは空にします。";
            return;
        }

        if (IsSameHotkey(hotkey, _acceptedShowHotkey))
        {
            _isStashHotkeyDuplicate = true;
            StashHotkeyError.Value = DuplicateStashHotkeyMessage;
            return;
        }

        StashHotkeyError.Value = string.Empty;
        _acceptedStashHotkey = hotkey;
        Enqueue(settings => settings with { StashHotkey = hotkey });

        // 打っている途中の入力は、打ち終えたときに確かめるので、ここでは見ない
        if (_isShowHotkeyDuplicate && _handledVersion == _inputVersion)
            OnHotkeyTyped(ShowHotkey.Value, _inputVersion);
    }

    /// <summary>
    /// 登録するホットキーがウィンドウを開くホットキーと同じになり、本体が前のキーへ戻したことを知らせる。
    /// ウィンドウを開くホットキーを変えて空いたキーを登録するほうに入れた後で、ウィンドウを開くホットキーが前のキーへ戻ったときなどに起きる。
    /// 入力欄には断った入力を残し、ウィンドウを開くホットキーを変えたら確かめ直す。
    /// </summary>
    /// <param name="fallback">使えなかったキーと、戻したキー。</param>
    private void ShowStashFallback(HotkeyFallback fallback)
    {
        if (fallback.Failed != _acceptedStashHotkey)
            return;

        _acceptedStashHotkey = fallback.Restored;
        // 知らせが届くまでにウィンドウを開くホットキーが変わっていれば、もう同じキーではない
        if (fallback.Failed != _handledStashText || !IsSameHotkey(fallback.Failed, _acceptedShowHotkey))
            return;

        _isStashHotkeyDuplicate = true;
        StashHotkeyError.Value = DuplicateStashHotkeyMessage;
    }

    /// <summary>登録するホットキーが、ウィンドウを開くホットキーと同じときのお知らせ。</summary>
    private const string DuplicateStashHotkeyMessage = "ウィンドウを開くホットキーと同じです。別のキーにしてください。";

    /// <summary>
    /// 2つのホットキーが、書き方の違いを除いて同じキーかどうかを返す。
    /// </summary>
    /// <param name="first">1つ目。</param>
    /// <param name="second">2つ目。</param>
    /// <returns>同じキーなら <see langword="true"/>。どちらかを読み取れなければ <see langword="false"/>。</returns>
    private static bool IsSameHotkey(string first, string second) =>
        HotkeyGesture.TryParse(first, out var a) && HotkeyGesture.TryParse(second, out var b) && a == b;

    /// <summary>
    /// フォルダを選ばせて、検索の対象に追加する。追加してあるフォルダは追加しない。
    /// </summary>
    /// <remarks>
    /// 保存では、ウィンドウが持っている一覧ではなく、保存の直前に読み直した一覧に追加する。
    /// ウィンドウを開いている間に利用者がファイルで外したフォルダを、書き戻さないため。
    /// </remarks>
    private void AddFolder()
    {
        if (_folderPicker.Pick() is not { } folder || IndexFolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            return;

        IndexFolders.Add(folder);
        Enqueue(settings => settings.IndexFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)
            ? settings
            : settings with { IndexFolders = [.. settings.IndexFolders, folder] });
    }

    /// <summary>
    /// 検索の対象からフォルダを外す。保存では、保存の直前に読み直した一覧から外す。
    /// 大文字と小文字だけが違うものは同じフォルダとみなし、表示の一覧からも保存する一覧からもまとめて外す。
    /// </summary>
    /// <param name="folder">外すフォルダ。</param>
    private void RemoveFolder(string folder)
    {
        var matches = IndexFolders.Where(item => string.Equals(item, folder, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0)
            return;

        foreach (var match in matches)
            IndexFolders.Remove(match);

        Enqueue(settings => settings with
        {
            IndexFolders = settings.IndexFolders.Where(item => !string.Equals(item, folder, StringComparison.OrdinalIgnoreCase)).ToList(),
        });
    }

    /// <summary>
    /// 今の設定の一部を変えて保存する。前に保存できなかった変更があれば、先に当て直して一緒に保存する。
    /// </summary>
    /// <param name="change">設定の変え方。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>保存できたら <see langword="true"/>。</returns>
    private async ValueTask<bool> SaveAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken)
    {
        var changes = _unsavedChanges.Append(change).ToList();
        var saved = await _mediator.SendAsync(
            new SaveSettingsCommand(settings => changes.Aggregate(settings, (current, apply) => apply(current))),
            cancellationToken);
        if (saved)
            _unsavedChanges.Clear();
        else
            _unsavedChanges.Add(change);

        Message.Value = _unsavedChanges.Count == 0 ? string.Empty : SaveFailedMessage;
        return saved;
    }

    /// <summary>保存できなかったときのお知らせ。</summary>
    public const string SaveFailedMessage = "設定を保存できませんでした。settings.json に書き込めるかを確かめてください。";
}
