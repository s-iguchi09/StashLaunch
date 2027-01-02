using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.AutoTabs;
using StashLaunch.Features.FolderExpansion;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.Settings;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.Collections.ObjectModel;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// ドラッグを落としたときの内容。
/// </summary>
/// <param name="Index">落としたマスの位置。</param>
/// <param name="Targets">外から落としたファイル、フォルダ、URL。グリッドの中の並べ替えか、登録できるものがなければ空。</param>
/// <param name="ItemId">グリッドの中で動かした項目の ID。外からなら <see langword="null"/>。</param>
public sealed record StashDrop(int Index, IReadOnlyList<string> Targets, long? ItemId);

/// <summary>
/// タブの見出しへドラッグを落としたときの内容。
/// </summary>
/// <param name="Tab">落とした先のタブ。</param>
/// <param name="Targets">外から落としたファイル、フォルダ、URL。なければ空。</param>
/// <param name="ItemId">グリッドから動かした項目の ID。なければ <see langword="null"/>。</param>
/// <param name="TabId">見出しを動かしたタブの ID。なければ <see langword="null"/>。</param>
public sealed record TabDrop(TabViewModel Tab, IReadOnlyList<string> Targets, long? ItemId, long? TabId);

/// <summary>
/// Stash のグリッドとタブの ViewModel。登録、起動、外す操作、元に戻す操作、並べ替え、タブの操作、フォルダの展開を受け付ける。
/// </summary>
public sealed class StashBoardViewModel : IDisposable
{

    /// <summary>読み込みに失敗したときの案内。</summary>
    private const string LoadFailedMessage = "Stash の内容を読み込めませんでした。ログを確かめてください。";

    /// <summary>要求の送り先。</summary>
    private readonly IMediator _mediator;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<StashBoardViewModel> _logger;

    /// <summary>
    /// 元に戻せる操作。新しいものが上。ボタンも <c>Ctrl+Z</c> も上から戻す。
    /// 行った順の逆に戻すので、外したときの位置をそのまま使える。
    /// </summary>
    private readonly Stack<UndoEntry> _undo = new();

    /// <summary>
    /// 変更の操作(登録、移動、外す操作、元に戻す操作、タブの操作)と起動と読み込みの待ち行列。ボタン、キー、ドラッグのどれから来ても、
    /// 受け付けた順に1つずつ行う。対象の項目は受け付けたときに決めておく。
    /// </summary>
    private readonly Subject<Func<CancellationToken, ValueTask>> _edits = new();

    /// <summary>利用者のタブの一覧が変わったかもしれないことの通知元。</summary>
    private readonly Subject<Unit> _tabsChanged = new();

    /// <summary>待ち行列に、終わっていない操作がないかどうか。</summary>
    private readonly ReactiveProperty<bool> _isIdle = new(true);

    /// <summary>メモを確定した回数。確定ごとの番号にして、保存の結果が最後に確定したもののものかを見分ける。</summary>
    private int _memoCommits;

    /// <summary>
    /// 項目の ID ごとの、確定したがまだ表示に出ていないメモと、確定の番号と、保存が終わったかどうか。
    /// この間に書き直すときは、表示の古いメモではなく、これを元にする。
    /// </summary>
    private readonly Dictionary<long, (string Memo, int Commit, bool Saved)> _pendingMemos = [];

    /// <summary>項目の ID ごとの、保存できなかったメモ。項目のマスを次に出したときに、入力した文のまま編集を続ける。読み込みにも失敗してマスがないときのために、マスとは別に持つ。</summary>
    private readonly Dictionary<long, string> _unsavedMemos = [];

    /// <summary>展開した一覧でキーを受け取るかどうか。<see cref="UpdateExpansionKeys"/> で決める。</summary>
    private readonly ReactiveProperty<bool> _isExpanded = new(false);

    /// <summary>起動できたことの通知。</summary>
    private readonly Subject<Unit> _launched = new();

    /// <summary>「よく使う」タブ。</summary>
    private readonly TabViewModel _frequentTab;

    /// <summary>「履歴」タブ。</summary>
    private readonly TabViewModel _recentTab;

    /// <summary>「カテゴリ」タブ。</summary>
    private readonly TabViewModel _categoryTab;

    /// <summary>出す自動のタブ。設定で変わる。順に「よく使う」「履歴」「カテゴリ」。</summary>
    private (bool Frequent, bool Recent, bool Category) _autoTabs = (true, true, true);

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>待ち行列にある、終わっていない操作の数。</summary>
    private int _pendingEdits;

    /// <summary>読み込みの世代。古い読み込みの結果を捨てるために使う。</summary>
    private int _generation;

    /// <summary>リンク切れの確認の連番。最後に始めた確認の結果だけを反映するために使う。</summary>
    private int _missingSequence;

    /// <summary>起動を待ち行列に入れてから、終わるまでの間かどうか。続けて押されても、二重に起動しないために使う。</summary>
    private bool _launchPending;

    /// <summary>ウィンドウを隠した回数。起動を受け付けた後にウィンドウを隠していたら、その結果をウィンドウに反映しないために使う。</summary>
    private int _shownGeneration;

    /// <summary>最後の読み込みに失敗したかどうか。失敗していたら、次にウィンドウを隠すときに読み直す。</summary>
    private bool _loadFailed;

    /// <summary>次の読み込みで開くタブの ID(追加したタブや戻したタブ)。なければ <see langword="null"/>。</summary>
    private long? _selectTabAfterLoad;

    /// <summary>
    /// 自動のタブの項目に振った負の ID。種類と対象ごとに固定し、読み直しても変えない。鍵は <see cref="AutoTabCatalog.KeyOf"/>(URL は大文字と小文字を区別する)。
    /// ドラッグや起動を受け付けた後に読み直しても、受け付けた項目を ID で探せるようにするため。
    /// </summary>
    private readonly Dictionary<string, long> _autoIds = new(StringComparer.Ordinal);

    /// <summary>次の読み込みで、名前を変え始めるタブの ID(追加したタブ)。なければ <see langword="null"/>。</summary>
    private long? _renameTabAfterLoad;

    /// <summary>中身を展開しているマス。展開していなければ <see langword="null"/>。</summary>
    private StashTileViewModel? _expandedTile;

    /// <summary>
    /// 要求の送り先を指定して初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="canUseKeys">グリッドをキーで操作してよいか。検索欄に文字があるときは、矢印キーなどを検索欄に譲る。</param>
    /// <param name="logger">ログの出力先。</param>
    public StashBoardViewModel(IMediator mediator, Observable<bool> canUseKeys, ILogger<StashBoardViewModel> logger)
    {
        _mediator = mediator;
        _logger = logger;
        _launched.AddTo(ref _disposables);
        _tabsChanged.AddTo(ref _disposables);
        _isIdle.AddTo(ref _disposables);
        _isExpanded.AddTo(ref _disposables);
        _edits.AddTo(ref _disposables);
        _edits.SubscribeAwait(RunEditAsync, AwaitOperation.Sequential).AddTo(ref _disposables);
        SelectedIndex = new BindableReactiveProperty<int>(-1).AddTo(ref _disposables);
        DropIndex = new BindableReactiveProperty<int>(-1).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        UndoText = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        var metrics = new LayoutMetrics(AppSettings.DefaultColumns, AppSettings.DefaultRows, LayoutMetrics.MediumCellWidth, LayoutMetrics.MediumCellHeight, 1.0);
        Layout = new BindableReactiveProperty<LayoutMetrics>(metrics).AddTo(ref _disposables);
        ShowLabels = new BindableReactiveProperty<bool>(true).AddTo(ref _disposables);

        // 読み込むまでの間も見出しが並ぶよう、最初のタブと自動のタブを用意しておく
        var defaultTab = CreateTab(TabKind.Manual, StashDatabase.DefaultTabId, "Stash");
        _frequentTab = CreateTab(TabKind.Frequent, 0, "よく使う");
        _recentTab = CreateTab(TabKind.Recent, 0, "履歴");
        _categoryTab = CreateTab(TabKind.Category, 0, "カテゴリ");
        Tabs.Add(defaultTab);
        Tabs.Add(_frequentTab);
        Tabs.Add(_recentTab);
        Tabs.Add(_categoryTab);
        CurrentTab = new BindableReactiveProperty<TabViewModel>(defaultTab).AddTo(ref _disposables);
        IsManualTab = CurrentTab.Select(tab => tab.IsManual).ToReadOnlyBindableReactiveProperty(true).AddTo(ref _disposables);
        CurrentTab.Subscribe(tab =>
        {
            foreach (var t in Tabs)
                t.IsSelected.Value = ReferenceEquals(t, tab);
            UpdateDestinationTabs();
        }).AddTo(ref _disposables);

        var keys = canUseKeys.Replay(1).RefCount();
        var isManual = CurrentTab.Select(tab => tab.IsManual);
        var gridKeys = keys.CombineLatest<bool, bool, bool>(_isExpanded, (a, b) => a && !b);
        var manualKeys = gridKeys.CombineLatest<bool, bool, bool>(isManual, (a, b) => a && b);
        var expansionKeys = keys.CombineLatest<bool, bool, bool>(_isExpanded, (a, b) => a && b);

        LaunchCommand = new ReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        LaunchCommand.Subscribe(tile =>
        {
            // メモを書いている途中の入力欄のクリックでは開かない
            if (tile?.IsEditingMemo.Value == true)
                return;

            CollapseExpansion();
            EnqueueLaunch(tile?.Item);
        }).AddTo(ref _disposables);

        LaunchSelectedCommand = gridKeys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        LaunchSelectedCommand.Subscribe(_ => EnqueueLaunch(SelectedTile?.Item)).AddTo(ref _disposables);

        Keyboard = new BindableReactiveProperty<KeyboardRows>(KeyboardRows.Empty).AddTo(ref _disposables);
        LaunchByKeyCommand = keys.ToReactiveCommand<int>().AddTo(ref _disposables);
        LaunchByKeyCommand.Subscribe(virtualKey =>
        {
            // マスに出しているキーで探すので、列の数を変えてマスを作り直すまでの間も、見えているとおりに起動する
            if (Tiles.FirstOrDefault(tile => tile.ShortcutKey.Value?.VirtualKey == virtualKey) is not { } tile)
                return;

            CollapseExpansion();
            EnqueueLaunch(tile.Item);
        }).AddTo(ref _disposables);

        MoveSelectionCommand = gridKeys.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectionCommand.Subscribe(MoveSelection).AddTo(ref _disposables);

        MoveSelectionRowCommand = gridKeys.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectionRowCommand.Subscribe(rows => MoveSelection(rows * Columns)).AddTo(ref _disposables);

        MoveSelectedItemCommand = manualKeys.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectedItemCommand
            .Subscribe(offset =>
            {
                var item = SelectedTile?.Item;
                Enqueue(ct => MoveItemAsync(item, offset, ct));
            })
            .AddTo(ref _disposables);

        MoveSelectedItemRowCommand = manualKeys.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectedItemRowCommand
            .Subscribe(rows =>
            {
                var item = SelectedTile?.Item;
                var offset = rows * Columns;
                Enqueue(ct => MoveItemAsync(item, offset, ct));
            })
            .AddTo(ref _disposables);

        UnstashSelectedCommand = manualKeys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        UnstashSelectedCommand
            .Subscribe(_ =>
            {
                var item = SelectedTile?.Item;
                Enqueue(ct => UnstashAsync(item, ct));
            })
            .AddTo(ref _disposables);

        // ウィンドウの外へのドラッグと右クリックのメニューから外す。自動のタブの項目は外さない
        UnstashCommand = isManual.ToReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        UnstashCommand
            .Subscribe(tile =>
            {
                // マウスで操作したら、キーボードの選択は消す
                SelectedIndex.Value = -1;
                CollapseExpansion();
                var item = tile.Item;
                Enqueue(ct => UnstashAsync(item, ct));
            })
            .AddTo(ref _disposables);

        // Ctrl+Z は、元に戻せるものがあるときだけ受け取り、なければ検索欄の「元に戻す」に譲る
        var hasUndo = UndoText.Select(text => text.Length > 0);
        // ボタンは戻すものの名前を示すので、示しているものが変わりうる間(操作が終わるまで)は押せないようにする
        UndoCommand = hasUndo.CombineLatest(_isIdle, (a, b) => a && b).ToReactiveCommand<Unit>(false).AddTo(ref _disposables);
        UndoCommand.Subscribe(_ => Enqueue(UndoAsync)).AddTo(ref _disposables);
        // Ctrl+Z もボタンと同じく、操作が終わってから受け付ける。終わる前に受け付けると、先の外す操作が失敗したときに、前に外した別の項目を戻してしまう
        UndoByKeyCommand = keys.CombineLatest(hasUndo, _isIdle, (a, b, c) => a && b && c).ToReactiveCommand<Unit>(false).AddTo(ref _disposables);
        UndoByKeyCommand.Subscribe(_ => Enqueue(UndoAsync)).AddTo(ref _disposables);

        DragOverCommand = new ReactiveCommand<int>().AddTo(ref _disposables);
        DragOverCommand.Subscribe(index => DropIndex.Value = IsManualTab.Value ? index : -1).AddTo(ref _disposables);

        DropCommand = new ReactiveCommand<StashDrop>().AddTo(ref _disposables);
        DropCommand.Subscribe(drop =>
        {
            // 登録先は、落としたときに開いていたタブにする。順番を待つ間にタブを切り替えても変えない
            var tab = CurrentTab.Value;
            Enqueue(ct => DropAsync(drop, tab, ct));
        }).AddTo(ref _disposables);

        SelectTabCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        SelectTabCommand.Subscribe(SelectTab).AddTo(ref _disposables);

        CycleTabCommand = keys.ToReactiveCommand<int>().AddTo(ref _disposables);
        CycleTabCommand.Subscribe(offset =>
        {
            var index = Tabs.IndexOf(CurrentTab.Value);
            SelectTab(Tabs[((index + offset) % Tabs.Count + Tabs.Count) % Tabs.Count]);
        }).AddTo(ref _disposables);

        SelectTabAtCommand = keys.ToReactiveCommand<int>().AddTo(ref _disposables);
        SelectTabAtCommand.Subscribe(index =>
        {
            if (index >= 0 && index < Tabs.Count)
                SelectTab(Tabs[index]);
        }).AddTo(ref _disposables);

        AddTabCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        AddTabCommand.Subscribe(_ => Enqueue(AddTabAsync)).AddTo(ref _disposables);

        AddTabByKeyCommand = keys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        AddTabByKeyCommand.Subscribe(_ => Enqueue(AddTabAsync)).AddTo(ref _disposables);

        BeginRenameCommand = new ReactiveCommand<TabViewModel?>().AddTo(ref _disposables);
        BeginRenameCommand.Subscribe(tab => BeginRename(tab ?? CurrentTab.Value)).AddTo(ref _disposables);

        RenameCurrentTabCommand = keys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        RenameCurrentTabCommand.Subscribe(_ => BeginRename(CurrentTab.Value)).AddTo(ref _disposables);

        CommitRenameCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        CommitRenameCommand.Subscribe(CommitRename).AddTo(ref _disposables);

        CancelRenameCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        CancelRenameCommand.Subscribe(tab => tab.IsEditing.Value = false).AddTo(ref _disposables);

        // メモは縦型のリストで名前の下に出す。利用者のタブの項目だけに書ける
        BeginMemoCommand = isManual.ToReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        BeginMemoCommand.Subscribe(BeginMemo).AddTo(ref _disposables);
        CommitMemoCommand = new ReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        CommitMemoCommand.Subscribe(CommitMemo).AddTo(ref _disposables);
        CancelMemoCommand = new ReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        CancelMemoCommand.Subscribe(tile => tile.IsEditingMemo.Value = false).AddTo(ref _disposables);

        MoveTabLeftCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        MoveTabLeftCommand.Subscribe(tab => MoveTab(tab, -1)).AddTo(ref _disposables);

        MoveTabRightCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        MoveTabRightCommand.Subscribe(tab => MoveTab(tab, 1)).AddTo(ref _disposables);

        ClearTabCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        ClearTabCommand.Subscribe(tab =>
        {
            if (tab.IsManual)
                Enqueue(ct => ClearTabAsync(tab, ct));
        }).AddTo(ref _disposables);

        DeleteTabCommand = new ReactiveCommand<TabViewModel>().AddTo(ref _disposables);
        DeleteTabCommand.Subscribe(tab =>
        {
            if (tab.CanDelete)
                Enqueue(ct => DeleteTabAsync(tab, ct));
        }).AddTo(ref _disposables);

        TabDragOverCommand = new ReactiveCommand<TabViewModel?>().AddTo(ref _disposables);
        TabDragOverCommand.Subscribe(target =>
        {
            foreach (var tab in Tabs)
                tab.IsDropTarget.Value = ReferenceEquals(tab, target);
        }).AddTo(ref _disposables);

        TabDropCommand = new ReactiveCommand<TabDrop>().AddTo(ref _disposables);
        TabDropCommand.Subscribe(drop =>
        {
            foreach (var tab in Tabs)
                tab.IsDropTarget.Value = false;
            Enqueue(ct => TabDropAsync(drop, ct));
        }).AddTo(ref _disposables);

        HoverCommand = new ReactiveCommand<StashTileViewModel?>().AddTo(ref _disposables);
        HoverCommand.Subscribe(OnHover).AddTo(ref _disposables);

        ExpandSelectedCommand = gridKeys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        ExpandSelectedCommand.Subscribe(_ =>
        {
            if (SelectedTile is { CanExpand: true } tile)
                Expand(tile);
        }).AddTo(ref _disposables);

        ExpansionMoveCommand = expansionKeys.ToReactiveCommand<int>().AddTo(ref _disposables);
        ExpansionMoveCommand.Subscribe(offset => _expandedTile?.Expansion.Value?.MoveSelection(offset)).AddTo(ref _disposables);

        ExpansionEnterCommand = expansionKeys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        ExpansionEnterCommand.Subscribe(_ => _expandedTile?.Expansion.Value?.EnterSelected()).AddTo(ref _disposables);

        ExpansionBackCommand = expansionKeys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        ExpansionBackCommand.Subscribe(_ =>
        {
            // 最初のフォルダで戻ったら閉じる
            if (_expandedTile?.Expansion.Value?.GoBack() != true)
                CollapseExpansion();
        }).AddTo(ref _disposables);

        CollapseExpansionCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        CollapseExpansionCommand.Subscribe(_ => CollapseExpansion()).AddTo(ref _disposables);

        ExpansionLaunchCommand = expansionKeys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        ExpansionLaunchCommand.Subscribe(_ => _expandedTile?.Expansion.Value?.LaunchSelectedAsync()).AddTo(ref _disposables);

        SelectedIndex.Subscribe(index =>
        {
            foreach (var tile in Tiles)
                tile.IsSelected.Value = tile.Index == index;
            UpdateExpansionKeys();
        }).AddTo(ref _disposables);
        DropIndex.Subscribe(index =>
        {
            foreach (var tile in Tiles)
                tile.IsDropTarget.Value = tile.Index == index;
        }).AddTo(ref _disposables);
    }

    /// <summary>タブの見出し。利用者のタブを並び順に並べ、自動のタブを後ろに置く。</summary>
    public ObservableCollection<TabViewModel> Tabs { get; } = [];

    /// <summary>マスの項目を送れるタブ(右クリックのメニュー)。今開いているタブを除く、利用者のタブ。</summary>
    public ObservableCollection<TabViewModel> DestinationTabs { get; } = [];

    /// <summary>今開いているタブ。</summary>
    public BindableReactiveProperty<TabViewModel> CurrentTab { get; }

    /// <summary>今開いているタブが、利用者のタブかどうか。</summary>
    public IReadOnlyBindableReactiveProperty<bool> IsManualTab { get; }

    /// <summary>見出しごとのマスのまとまり。</summary>
    public ObservableCollection<TileGroupViewModel> Groups { get; } = [];

    /// <summary>グリッドのマス。まとまりのマスを順につないだもの。利用者のタブでは、項目のあるマスのあとに空きのマスが続く。</summary>
    public ObservableCollection<StashTileViewModel> Tiles { get; } = [];

    /// <summary>キーボードで選んでいるマスの位置。選んでいなければ -1。</summary>
    public BindableReactiveProperty<int> SelectedIndex { get; }

    /// <summary>ドラッグ中に、落とすと置かれるマスの位置。ドラッグしていなければ -1。</summary>
    public BindableReactiveProperty<int> DropIndex { get; }

    /// <summary>起動に失敗したときなどに出す案内。なければ空。</summary>
    public BindableReactiveProperty<string> Message { get; }

    /// <summary>「元に戻す」のボタンに出す文字。戻せるものがなければ空。</summary>
    public BindableReactiveProperty<string> UndoText { get; }

    /// <summary>起動できたことの通知。ウィンドウを隠すのに使う。</summary>
    public Observable<Unit> Launched => _launched;

    /// <summary>マスをクリックして起動するコマンド。</summary>
    public ReactiveCommand<StashTileViewModel> LaunchCommand { get; }

    /// <summary>選んでいるマスを起動するコマンド(<c>Enter</c>)。</summary>
    public ReactiveCommand<Unit> LaunchSelectedCommand { get; }

    /// <summary>マスの起動に使うキー。Windows のキーボードの配列で変わる。</summary>
    public BindableReactiveProperty<KeyboardRows> Keyboard { get; }

    /// <summary>キーに合うマスを起動するコマンド(<c>Alt</c> と文字のキー)。引数は仮想キーコード。</summary>
    public ReactiveCommand<int> LaunchByKeyCommand { get; }

    /// <summary>選ぶマスを動かすコマンド。引数は動かす量(左右は ±1、上下は ±列の数)。</summary>
    public ReactiveCommand<int> MoveSelectionCommand { get; }

    /// <summary>選んでいる項目を動かすコマンド(<c>Ctrl+矢印</c>)。引数は動かす量。</summary>
    public ReactiveCommand<int> MoveSelectedItemCommand { get; }

    /// <summary>選んでいるマスを、引数の行の数だけ上下に動かす(負なら上)。</summary>
    public ReactiveCommand<int> MoveSelectionRowCommand { get; }

    /// <summary>選んでいる項目を、引数の行の数だけ上下に動かす(負なら上)。利用者のタブだけで使える。</summary>
    public ReactiveCommand<int> MoveSelectedItemRowCommand { get; }

    /// <summary>グリッドの列と行の数と、マスの大きさ。設定と画面の大きさで変わる。</summary>
    public BindableReactiveProperty<LayoutMetrics> Layout { get; }

    /// <summary>マスの下に名前を出すかどうか。出さないときは、マウスを置いたときの説明だけで示す。</summary>
    public BindableReactiveProperty<bool> ShowLabels { get; }

    /// <summary>グリッドの列の数。</summary>
    public int Columns => Layout.Value.Columns;

    /// <summary>スクロールせずに見える行の数。</summary>
    public int VisibleRows => Layout.Value.Rows;

    /// <summary>待ち行列の操作(保存や読み込み)が残っていないかどうか。</summary>
    public bool IsIdle => _isIdle.Value;

    /// <summary>待ち行列の操作(保存や読み込み)がすべて終わった。</summary>
    public Observable<Unit> Settled => _isIdle.Skip(1).Where(isIdle => isIdle).AsUnitObservable();

    /// <summary>
    /// 待ち行列の操作(保存や読み込み)がすべて終わるまで待つ。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="timeout">待つ長さの上限。応答のないネットワークの項目を起動しているときなど、すぐには終わらない操作もあるため。</param>
    /// <returns>すべて終わったら <see langword="true"/>。上限まで待っても残っていれば <see langword="false"/>。</returns>
    public async Task<bool> WaitUntilSettledAsync(TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            await _isIdle.FirstAsync(isIdle => isIdle, cancellation.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>ウィンドウを開いたときに開くタブ。設定で変わる。</summary>
    public InitialTab InitialTab { get; set; } = InitialTab.FirstTab;

    /// <summary>タブを切り替えた回数。待ち行列に積んだ初期のタブの選び直しより後に、利用者が選んだタブを上書きしないために数える。</summary>
    private int _tabSelections;

    /// <summary>初めの読み込みで、初期のタブを開いたかどうか。開く前に切り替えると、データベースを開く前に読み込んでしまう。</summary>
    private bool _initialTabApplied;

    /// <summary>
    /// ウィンドウを隠している間に、初期のタブへ切り替えておく。初めの読み込みの前なら、その読み込みで開くので何もしない。
    /// </summary>
    public void ApplyInitialTab()
    {
        if (!_initialTabApplied)
            return;

        SelectInitialTab();

        // 自動のタブを出し直す読み込みが待ち行列にあると、今の見出しには初期のタブがないことがあるので、その後にもう一度選ぶ。
        // それまでにウィンドウを開いてタブを選んでいたら、その選択を残す
        var selections = _tabSelections;
        Enqueue(_ =>
        {
            if (_tabSelections == selections)
                SelectInitialTab();
            return ValueTask.CompletedTask;
        });
    }

    /// <summary>
    /// 今の見出しの一覧から初期のタブを選んで開く。「前回開いていたタブ」なら何もしない。
    /// </summary>
    private void SelectInitialTab()
    {
        if (InitialTabIn(Tabs) is { } initial)
            SelectTab(initial);
    }

    /// <summary>
    /// 見出しの一覧から、初期のタブを選ぶ。
    /// </summary>
    /// <param name="tabs">見出しの一覧。</param>
    /// <returns>初期のタブ。「前回開いていたタブ」なら <see langword="null"/>。</returns>
    private TabViewModel? InitialTabIn(IReadOnlyList<TabViewModel> tabs) => InitialTab switch
    {
        InitialTab.FirstTab => tabs.FirstOrDefault(),
        InitialTab.Frequent => tabs.Contains(_frequentTab) ? _frequentTab : tabs.FirstOrDefault(),
        _ => null,
    };

    /// <summary>選んでいる項目を外すコマンド(<c>Delete</c>)。</summary>
    public ReactiveCommand<Unit> UnstashSelectedCommand { get; }

    /// <summary>指定のマスの項目を外すコマンド(ウィンドウの外へのドラッグ、右クリックのメニュー)。</summary>
    public ReactiveCommand<StashTileViewModel> UnstashCommand { get; }

    /// <summary>最後の操作を元に戻すコマンド(ボタン)。</summary>
    public ReactiveCommand<Unit> UndoCommand { get; }

    /// <summary>最後の操作を元に戻すコマンド(<c>Ctrl+Z</c>)。</summary>
    public ReactiveCommand<Unit> UndoByKeyCommand { get; }

    /// <summary>ドラッグ中に、落とす先のマスが変わったことを受け取るコマンド。引数はマスの位置か -1。</summary>
    public ReactiveCommand<int> DragOverCommand { get; }

    /// <summary>ドラッグを落としたことを受け取るコマンド。</summary>
    public ReactiveCommand<StashDrop> DropCommand { get; }

    /// <summary>タブを開くコマンド(見出しのクリック)。</summary>
    public ReactiveCommand<TabViewModel> SelectTabCommand { get; }

    /// <summary>隣のタブを開くコマンド(<c>Ctrl+Tab</c>、<c>Ctrl+Shift+Tab</c>)。引数は動かす量。</summary>
    public ReactiveCommand<int> CycleTabCommand { get; }

    /// <summary>指定の位置のタブを開くコマンド(<c>Ctrl+数字</c>)。引数は 0 からの位置。</summary>
    public ReactiveCommand<int> SelectTabAtCommand { get; }

    /// <summary>タブを追加するコマンド(「+」のボタン)。</summary>
    public ReactiveCommand<Unit> AddTabCommand { get; }

    /// <summary>タブを追加するコマンド(<c>Ctrl+T</c>)。</summary>
    public ReactiveCommand<Unit> AddTabByKeyCommand { get; }

    /// <summary>タブの名前を変え始めるコマンド(見出しのダブルクリック、右クリックのメニュー)。引数がなければ今のタブ。</summary>
    public ReactiveCommand<TabViewModel?> BeginRenameCommand { get; }

    /// <summary>今のタブの名前を変え始めるコマンド(<c>F2</c>)。</summary>
    public ReactiveCommand<Unit> RenameCurrentTabCommand { get; }

    /// <summary>タブの名前を確定するコマンド(<c>Enter</c>、ほかへのフォーカスの移動)。</summary>
    public ReactiveCommand<TabViewModel> CommitRenameCommand { get; }

    /// <summary>タブの名前の変更をやめるコマンド(<c>Esc</c>)。</summary>
    public ReactiveCommand<TabViewModel> CancelRenameCommand { get; }

    /// <summary>項目のメモを書き始めるコマンド(右クリックのメニュー)。</summary>
    public ReactiveCommand<StashTileViewModel> BeginMemoCommand { get; }

    /// <summary>書いたメモを確定するコマンド(Enter、入力欄からフォーカスが外れたとき)。</summary>
    public ReactiveCommand<StashTileViewModel> CommitMemoCommand { get; }

    /// <summary>メモを書くのをやめるコマンド(Esc)。</summary>
    public ReactiveCommand<StashTileViewModel> CancelMemoCommand { get; }

    /// <summary>タブを左へ動かすコマンド。</summary>
    public ReactiveCommand<TabViewModel> MoveTabLeftCommand { get; }

    /// <summary>タブを右へ動かすコマンド。</summary>
    public ReactiveCommand<TabViewModel> MoveTabRightCommand { get; }

    /// <summary>タブの項目をすべて外すコマンド。</summary>
    public ReactiveCommand<TabViewModel> ClearTabCommand { get; }

    /// <summary>タブを項目ごと消すコマンド。</summary>
    public ReactiveCommand<TabViewModel> DeleteTabCommand { get; }

    /// <summary>ドラッグ中に、落とす先のタブが変わったことを受け取るコマンド。外れたら <see langword="null"/>。</summary>
    public ReactiveCommand<TabViewModel?> TabDragOverCommand { get; }

    /// <summary>タブの見出しへドラッグを落としたことを受け取るコマンド。</summary>
    public ReactiveCommand<TabDrop> TabDropCommand { get; }

    /// <summary>マウスをマスの上にしばらく置いたことを受け取るコマンド。フォルダなら中身を展開する。</summary>
    public ReactiveCommand<StashTileViewModel?> HoverCommand { get; }

    /// <summary>選んでいるフォルダの中身を展開するコマンド(<c>Shift+→</c>)。</summary>
    public ReactiveCommand<Unit> ExpandSelectedCommand { get; }

    /// <summary>展開した中身の、選ぶ項目を動かすコマンド(<c>↑</c>、<c>↓</c>)。</summary>
    public ReactiveCommand<int> ExpansionMoveCommand { get; }

    /// <summary>展開した中身の、選んでいるフォルダへ入るコマンド(<c>→</c>)。</summary>
    public ReactiveCommand<Unit> ExpansionEnterCommand { get; }

    /// <summary>展開した中身の、上のフォルダへ戻るコマンド(<c>←</c>)。最初のフォルダなら閉じる。</summary>
    public ReactiveCommand<Unit> ExpansionBackCommand { get; }

    /// <summary>展開した中身の、選んでいる項目を起動するコマンド(<c>Enter</c>)。</summary>
    public ReactiveCommand<Unit> ExpansionLaunchCommand { get; }

    /// <summary>展開した中身を閉じるコマンド。グリッドをスクロールしたときに使う(一覧はマスに付いて動かないため)。</summary>
    public ReactiveCommand<Unit> CollapseExpansionCommand { get; }

    /// <summary>選んでいるマス。選んでいなければ <see langword="null"/>。</summary>
    private StashTileViewModel? SelectedTile =>
        SelectedIndex.Value >= 0 && SelectedIndex.Value < Tiles.Count && !Tiles[SelectedIndex.Value].IsEmpty ? Tiles[SelectedIndex.Value] : null;

    /// <summary>項目の数。</summary>
    private int ItemCount => Tiles.Count(tile => !tile.IsEmpty);

    /// <summary>
    /// 利用者のタブの一覧が変わったかもしれないことの知らせ。一覧を読み込んだときと、名前の変更を保存したときに、UI スレッドで通知する。
    /// 読み込みと変更は重なることがあるので、一覧そのものは渡さない。受け取った側が、そのときのものを読む。
    /// </summary>
    public Observable<Unit> TabsChanged => _tabsChanged;

    /// <summary>
    /// タブの一覧と、今のタブの項目を読み込み直し、マスを作り直す。リンク切れとアイコンは、待たずにあとから順に反映する。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>読み込みの完了。</returns>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var generation = ++_generation;
        IReadOnlyList<(StashItem Item, bool IsPinned, string Group)> rows;
        TabViewModel tab;
        try
        {
            var tabs = await _mediator.QueryAsync(new GetTabsQuery(), cancellationToken);
            if (generation != _generation)
                return;
            SyncTabs(tabs);
            _tabsChanged.OnNext(Unit.Default);
            tab = CurrentTab.Value;
            rows = await LoadRowsAsync(tab, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // ネイティブの SQLite が読み込めないときなども含め、失敗を覚えておいて後で読み直す
            _logger.LogError(ex, "Stash の項目を読み込めませんでした。");
            if (generation != _generation)
                return;

            // 古いマスを残すと、外したはずの項目を起動できてしまうので、空にする
            _loadFailed = true;
            Rebuild([], CurrentTab.Value);
            Message.Value = LoadFailedMessage;
            return;
        }

        if (generation != _generation || !ReferenceEquals(tab, CurrentTab.Value))
            return;

        // 前の読み込みの失敗の案内が残っていれば消す。登録の失敗などのほかの案内は残す
        if (_loadFailed && Message.Value == LoadFailedMessage)
            Message.Value = string.Empty;
        _loadFailed = false;

        Rebuild(rows, tab);

        // リンク切れとアイコンは時間がかかることがある(ネットワークの場所など)ので待たない。
        // 待つと、変更の操作の待ち行列がその間止まる
        _ = DecorateAsync(Tiles.Where(tile => !tile.IsEmpty).ToList(), generation);
    }

    /// <summary>
    /// ウィンドウを隠すときに、選択と案内を消し、展開した中身を閉じる。リンク切れの状態は、次に開くときのために調べ直す。前の読み込みに失敗していたら読み直す。
    /// </summary>
    /// <remarks>
    /// マスは作り直さない。作り直すと UI スレッドがしばらく塞がり、すぐ次に押したホットキーの受信が遅れる。
    /// </remarks>
    public void Reset()
    {
        _shownGeneration++;
        CollapseExpansion();
        SelectedIndex.Value = -1;
        DropIndex.Value = -1;
        Message.Value = string.Empty;

        // 入力の途中で隠すと、入力欄からフォーカスが外れたことが届かないので、ここで確定する
        foreach (var tab in Tabs.ToList())
            CommitRename(tab);
        CommitEditingMemo();

        // 次に出したときに開くタブへ切り替えておく。タブが変わるときだけ読み直す
        ApplyInitialTab();

        if (_loadFailed)
        {
            // 前に読み込めなかったときは、次に出すときのために読み直す
            _ = LoadAsync();
            return;
        }

        _ = DecorateAsync(Tiles.Where(tile => !tile.IsEmpty).ToList(), _generation);
    }

    /// <summary>
    /// 列と行の数と、マスの大きさを変える。列か行の数が変わったときだけ、マスを作り直す。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="metrics">列と行の数と、マスの大きさ。</param>
    /// <param name="showLabels">マスの下に名前を出すかどうか。</param>
    public void ApplyLayout(LayoutMetrics metrics, bool showLabels)
    {
        ShowLabels.Value = showLabels;
        var previous = Layout.Value;
        if (previous == metrics)
            return;

        Layout.Value = metrics;
        if (previous.Columns != metrics.Columns || previous.Rows != metrics.Rows || previous.ItemCapacity != metrics.ItemCapacity)
        {
            CollapseExpansion();
            SelectedIndex.Value = -1;
            Enqueue(ct => new ValueTask(LoadAsync(ct)));
        }
    }

    /// <summary>
    /// マスの起動に使うキーを変える。マスは作り直さず、割り当てだけを変える。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="keyboard">マスの起動に使うキー。</param>
    public void ApplyKeyboard(KeyboardRows keyboard)
    {
        Keyboard.Value = keyboard;
        UpdateShortcutKeys();
    }

    /// <summary>
    /// 項目のあるマスに、位置に合うキーを割り当てる。
    /// </summary>
    private void UpdateShortcutKeys()
    {
        foreach (var tile in Tiles)
            tile.ShortcutKey.Value = tile.IsEmpty ? null : Keyboard.Value.KeyAt(tile.Index, Columns);
    }

    /// <summary>
    /// 出す自動のタブを変える。変わったときだけ、タブを読み直す。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="frequent">「よく使う」を出すかどうか。</param>
    /// <param name="recent">「履歴」を出すかどうか。</param>
    /// <param name="category">「カテゴリ」を出すかどうか。</param>
    public void ApplyAutoTabs(bool frequent, bool recent, bool category)
    {
        if (_autoTabs == (frequent, recent, category))
            return;

        _autoTabs = (frequent, recent, category);
        Enqueue(ct => new ValueTask(LoadAsync(ct)));
    }

    /// <summary>
    /// 自動のタブの元(起動の記録、検索の索引)が変わったことを受け取る。自動のタブを開いていれば読み直す。UI スレッドで呼ぶ。
    /// </summary>
    public void RefreshAutoTab()
    {
        if (!CurrentTab.Value.IsManual)
            Enqueue(ct => new ValueTask(LoadAsync(ct)));
    }

    /// <summary>
    /// 展開しているフォルダの中身を閉じる。
    /// </summary>
    /// <returns>閉じたら <see langword="true"/>。展開していなければ <see langword="false"/>。</returns>
    public bool CollapseExpansion()
    {
        if (_expandedTile is not { } tile)
            return false;

        _expandedTile = null;
        var expansion = tile.Expansion.Value;
        tile.IsExpanded.Value = false;
        tile.Expansion.Value = null;
        expansion?.Dispose();
        _isExpanded.Value = false;
        return true;
    }

    /// <summary>
    /// 開いているタブを登録先に決める。自動のタブを開いているときは、最初のタブにする。UI スレッドで呼ぶ。
    /// </summary>
    /// <returns>ファイル、フォルダ、URL の一覧を、決めたタブの末尾に登録する処理。UI スレッドで呼ぶ。</returns>
    public Action<IReadOnlyList<string>> BeginStashToCurrentTab()
    {
        var tab = CurrentTab.Value.IsManual ? CurrentTab.Value : Tabs.First(t => t.IsManual);
        return targets => TabDropCommand.Execute(new TabDrop(tab, targets, null, null));
    }

    /// <summary>
    /// ウィンドウの外から受け取った変更(右クリックメニューからの登録など)を、ほかの変更の操作と同じ待ち行列で行う。UI スレッドで呼ぶ。
    /// </summary>
    /// <remarks>
    /// グリッドでの操作と順番をそろえ、表示と食い違わないようにする。変わったときは、読み込み直してから完了する。
    /// </remarks>
    /// <typeparam name="T">結果の型。</typeparam>
    /// <param name="change">変更の処理。</param>
    /// <param name="isChanged">結果から、内容が変わったかを判断する処理。</param>
    /// <param name="removed">結果から、元に戻せるようにする外した項目を取り出す処理。省略すると、履歴に載せない。</param>
    /// <returns>変更の結果。変更の処理が投げた例外は、このタスクで投げる。</returns>
    public Task<T> EnqueueExternalChangeAsync<T>(Func<CancellationToken, ValueTask<T>> change, Func<T, bool> isChanged, Func<T, StashItem?>? removed = null)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(async ct =>
        {
            try
            {
                var result = await change(ct);
                if (removed?.Invoke(result) is { } item)
                    PushUndo(new ItemUndo(item));
                if (isChanged(result))
                {
                    try
                    {
                        await LoadAsync(ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        // 変更は保存済みなので、終了の途中で読み直せなくても、失敗にはしない
                    }
                }
                completion.TrySetResult(result);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        });
        return completion.Task;
    }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose()
    {
        CollapseExpansion();
        foreach (var tile in Tiles)
            tile.Dispose();
        foreach (var tab in Tabs)
            tab.Dispose();
        _disposables.Dispose();
    }

    /// <summary>
    /// タブの見出しを作る。
    /// </summary>
    /// <param name="kind">種類。</param>
    /// <param name="id">利用者のタブの ID。自動のタブなら 0。</param>
    /// <param name="name">名前。</param>
    /// <returns>見出し。</returns>
    private TabViewModel CreateTab(TabKind kind, long id, string name) =>
        new(kind, id, name, (tab, tile) => Enqueue(ct => SendToTabAsync(tile, tab, ct)));

    /// <summary>
    /// 読んだタブの一覧に、見出しを合わせる。消えたタブを開いていたら、最初のタブを開く。
    /// </summary>
    /// <param name="tabs">利用者のタブ。並び順。</param>
    private void SyncTabs(IReadOnlyList<StashTab> tabs)
    {
        var existing = Tabs.Where(tab => tab.IsManual).ToDictionary(tab => tab.Id);
        var next = new List<TabViewModel>();
        foreach (var stashTab in tabs)
        {
            if (existing.Remove(stashTab.Id, out var tab))
            {
                // 名前を変えている途中なら、打っている文字を残す
                if (!tab.IsEditing.Value)
                    tab.Name.Value = stashTab.Name;
            }
            else
            {
                tab = CreateTab(TabKind.Manual, stashTab.Id, stashTab.Name);
            }

            next.Add(tab);
        }

        if (_autoTabs.Frequent)
            next.Add(_frequentTab);
        if (_autoTabs.Recent)
            next.Add(_recentTab);
        if (_autoTabs.Category)
            next.Add(_categoryTab);

        if (!next.SequenceEqual(Tabs))
        {
            Tabs.Clear();
            foreach (var tab in next)
                Tabs.Add(tab);
        }

        var current = CurrentTab.Value;

        // 起動して初めて読むときは、初期のタブを開く。読み終わる前に利用者がタブを選んでいたら、その選択を残す
        if (!_initialTabApplied)
        {
            _initialTabApplied = true;
            if (_tabSelections == 0)
                current = InitialTabIn(next) ?? current;
        }

        if (_selectTabAfterLoad is { } selectId && next.FirstOrDefault(tab => tab.IsManual && tab.Id == selectId) is { } selected)
            current = selected;
        else if (!next.Contains(current))
            current = next[0];
        _selectTabAfterLoad = null;

        if (!ReferenceEquals(current, CurrentTab.Value))
        {
            SelectedIndex.Value = -1;
            CurrentTab.Value = current;
        }
        else
        {
            UpdateDestinationTabs();
        }

        // 隠していた自動のタブを出し直したときに、前に選んでいた印が残らないよう、開いているタブだけに印を付ける
        foreach (var tab in Tabs)
            tab.IsSelected.Value = ReferenceEquals(tab, CurrentTab.Value);

        foreach (var removed in existing.Values)
            removed.Dispose();

        if (_renameTabAfterLoad is { } renameId && next.FirstOrDefault(tab => tab.IsManual && tab.Id == renameId) is { } renaming)
            BeginRename(renaming);
        _renameTabAfterLoad = null;
    }

    /// <summary>
    /// 右クリックのメニューで送れるタブを、今のタブに合わせる。
    /// </summary>
    private void UpdateDestinationTabs()
    {
        DestinationTabs.Clear();
        foreach (var tab in Tabs.Where(tab => tab.IsManual && !ReferenceEquals(tab, CurrentTab.Value)))
            DestinationTabs.Add(tab);
    }

    /// <summary>
    /// タブの項目を読む。自動のタブの項目には、ほかと重ならない負の ID を、種類と対象ごとに固定して振る。
    /// </summary>
    /// <param name="tab">タブ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>項目と、📌 の印を出すかと、見出し。</returns>
    private async Task<IReadOnlyList<(StashItem Item, bool IsPinned, string Group)>> LoadRowsAsync(TabViewModel tab, CancellationToken cancellationToken)
    {
        if (tab.IsManual)
        {
            var items = await _mediator.QueryAsync(new GetTabItemsQuery(tab.Id), cancellationToken);
            return items.Select(item => (item, false, string.Empty)).ToList();
        }

        IReadOnlyList<AutoTabItem> auto = tab.Kind switch
        {
            TabKind.Frequent => await _mediator.QueryAsync(new GetFrequentItemsQuery(Layout.Value.ItemCapacity), cancellationToken),
            TabKind.Recent => await _mediator.QueryAsync(new GetRecentItemsQuery(Layout.Value.ItemCapacity * 2), cancellationToken),
            _ => await _mediator.QueryAsync(new GetCategoryItemsQuery(), cancellationToken),
        };
        return auto.Select((item, i) => (new StashItem(AutoIdOf(item.Kind, item.Target), 0, item.Kind, item.Target, item.Name, i), item.IsStashed, item.Group)).ToList();
    }

    /// <summary>
    /// 自動のタブの項目の ID を返す。初めての種類と対象なら、新しい負の ID を振る。
    /// </summary>
    /// <param name="kind">種類。</param>
    /// <param name="target">対象。</param>
    /// <returns>負の ID。</returns>
    private long AutoIdOf(StashItemKind kind, string target)
    {
        var key = $"{(int)kind}|{AutoTabCatalog.KeyOf(kind, target)}";
        if (!_autoIds.TryGetValue(key, out var id))
        {
            id = -(_autoIds.Count + 1);
            _autoIds[key] = id;
        }

        return id;
    }

    /// <summary>
    /// 項目からマスを作り直す。利用者のタブでは、空きのマスを追加して、少なくとも見える行を埋める。
    /// 「カテゴリ」タブでは、見出しごとに行の終わりまで空きのマスで埋める。
    /// </summary>
    /// <param name="rows">並び順の項目と、📌 の印を出すかと、見出し。</param>
    /// <param name="tab">項目を読んだタブ。</param>
    private void Rebuild(IReadOnlyList<(StashItem Item, bool IsPinned, string Group)> rows, TabViewModel tab)
    {
        // 自動のタブは索引の変化で読み直し、同じ位置に別の項目が入ることがあるので、選んでいた項目を ID で追う
        var selectedId = tab.IsManual ? null : SelectedTile?.Item?.Id;

        // 展開していた中身は、作り直した後も同じ項目(ID と対象が同じ)のマスがあれば、そのマスへ引き継ぐ。なければ閉じる
        var expanded = DetachExpansion();

        // 別の項目のメモを保存した後の読み直しなどで、書いている途中のメモを消さないよう、同じ項目のマスへ引き継ぐ
        var editingMemo = Tiles.FirstOrDefault(tile => tile.IsEditingMemo.Value) is { Item: { } editingItem } editingTile
            ? (Id: editingItem.Id, Text: editingTile.EditingMemo.Value)
            : ((long Id, string Text)?)null;
        foreach (var tile in Tiles)
            tile.Dispose();
        Tiles.Clear();
        Groups.Clear();

        // 保存の直後に必ず読み直すので、ここへ来るのは保存より後に読んだ結果だけ。
        // 保存できたメモは、ほかのタブの項目のものも、次に出すときに読み直すので、覚えておかなくてよい
        foreach (var savedId in _pendingMemos.Where(pending => pending.Value.Saved).Select(pending => pending.Key).ToList())
            _pendingMemos.Remove(savedId);

        if (tab.IsManual)
        {
            // 項目の後ろに、落とす先にできる空きのマスを1つ以上置き、行の終わりまで埋める
            var cells = Math.Max(Columns * VisibleRows, (rows.Count / Columns + 1) * Columns);
            for (var i = 0; i < cells; i++)
                Tiles.Add(new StashTileViewModel(i, i < rows.Count ? rows[i].Item : null));
            Groups.Add(new(string.Empty, Tiles.ToList()));
        }
        else
        {
            foreach (var group in rows.GroupBy(row => row.Group))
            {
                var tiles = new List<StashTileViewModel>();
                foreach (var row in group)
                    tiles.Add(new StashTileViewModel(Tiles.Count + tiles.Count, row.Item, row.IsPinned));

                // 見出しのあるまとまりは、上下の矢印で列がずれないよう、行の終わりまで埋める
                while (group.Key.Length > 0 && tiles.Count % Columns != 0)
                    tiles.Add(new StashTileViewModel(Tiles.Count + tiles.Count, null, isDropSlot: false));

                foreach (var tile in tiles)
                    Tiles.Add(tile);
                Groups.Add(new(group.Key, tiles));
            }
        }

        if (selectedId is { } id)
            SelectedIndex.Value = Tiles.FirstOrDefault(tile => tile.Item?.Id == id)?.Index ?? -1;

        // 読み込みに失敗して項目が消えたときも、書いている途中の文を、次に項目を出したときに続けられるようにする
        if (editingMemo is { } lost && Tiles.All(tile => tile.Item?.Id != lost.Id))
            _unsavedMemos[lost.Id] = lost.Text;

        if (tab.IsManual && editingMemo is { } memo && Tiles.FirstOrDefault(tile => tile.Item?.Id == memo.Id) is { } memoTile)
        {
            // 同じ項目の保存できなかった入力は、今書いている文の元になっているので、後から戻さない
            _unsavedMemos.Remove(memo.Id);
            memoTile.EditingMemo.Value = memo.Text;
            memoTile.KeepsMemoSelection.Value = true;
            memoTile.IsEditingMemo.Value = true;
        }
        else if (tab.IsManual && editingMemo is null
            && Tiles.FirstOrDefault(tile => tile.Item is { } item && _unsavedMemos.ContainsKey(item.Id)) is { Item: { } unsavedItem } unsavedTile)
        {
            // 保存できなかったメモは、入力した文のまま編集を続ける。編集できるのは1つずつなので、ほかの項目の分は次の読み込みまで残す
            unsavedTile.EditingMemo.Value = _unsavedMemos[unsavedItem.Id];
            _unsavedMemos.Remove(unsavedItem.Id);
            unsavedTile.KeepsMemoSelection.Value = true;
            unsavedTile.IsEditingMemo.Value = true;
        }

        if (expanded is var (parent, expansion))
            AttachExpansion(parent, expansion);

        UpdateShortcutKeys();

        foreach (var tile in Tiles)
            tile.IsSelected.Value = tile.Index == SelectedIndex.Value;

        if (SelectedIndex.Value >= 0 && SelectedTile is null)
            SelectedIndex.Value = Tiles.LastOrDefault(tile => !tile.IsEmpty && tile.Index < SelectedIndex.Value)?.Index ?? -1;
    }

    /// <summary>
    /// リンク切れを調べ直し、まだないアイコンを取得してマスに反映する。
    /// ネットワークの場所の応答が遅くても、この PC の中の項目の表示が待たされないよう、分けて並行に行う。
    /// </summary>
    /// <param name="tiles">項目のあるマス。</param>
    /// <param name="generation">調べ始めたときの読み込みの世代。途中で読み込み直したら反映をやめる。</param>
    /// <returns>処理の完了。</returns>
    private Task DecorateAsync(IReadOnlyList<StashTileViewModel> tiles, int generation)
    {
        var sequence = ++_missingSequence;
        return Task.WhenAll(tiles
            .GroupBy(tile => tile.Item!.IsRemote)
            .Select(group => DecorateGroupAsync(group.ToList(), generation, sequence)));
    }

    /// <summary>
    /// 渡されたマスについて、リンク切れを調べ直し、まだないアイコンを順に取得して反映する。
    /// </summary>
    /// <remarks>
    /// 前に取り出せなかったアイコンも、ここで取り直す(つながらなかったネットワークの場所が戻ったときなど)。
    /// </remarks>
    /// <param name="tiles">項目のあるマス。</param>
    /// <param name="generation">調べ始めたときの読み込みの世代。途中で読み込み直したら反映をやめる。</param>
    /// <param name="sequence">リンク切れの確認の連番。</param>
    /// <returns>処理の完了。</returns>
    private async Task DecorateGroupAsync(IReadOnlyList<StashTileViewModel> tiles, int generation, int sequence)
    {
        if (!await RefreshMissingAsync(tiles, generation, sequence, CancellationToken.None))
            return;

        foreach (var tile in tiles.Where(tile => tile.Icon.Value is null))
        {
            // 読み込み直されていたら(外した項目があるときなど)、次の取得を始めない
            if (generation != _generation)
                return;
            var icon = await _mediator.QueryAsync(new GetItemIconQuery(tile.Item!), CancellationToken.None);
            if (generation != _generation)
                return;
            tile.Icon.Value = icon;
        }
    }

    /// <summary>
    /// マスの項目が見つかるかを調べ直し、リンク切れの表示に反映する。
    /// </summary>
    /// <param name="tiles">項目のあるマス。</param>
    /// <param name="generation">調べ始めたときの読み込みの世代。途中で読み込み直したら反映しない。</param>
    /// <param name="sequence">この確認の連番。後から始めた確認があれば反映しない。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>反映したら <see langword="true"/>。読み込み直されていたら <see langword="false"/>。</returns>
    private async Task<bool> RefreshMissingAsync(IReadOnlyList<StashTileViewModel> tiles, int generation, int sequence, CancellationToken cancellationToken)
    {
        var missing = await _mediator.QueryAsync(new FindMissingItemsQuery(tiles.Select(tile => tile.Item!).ToList()), cancellationToken);
        if (generation != _generation)
            return false;
        if (sequence != _missingSequence)
            return true; // 後から始めた確認が反映するので、古い結果は捨てる。アイコンの取得は続ける
        foreach (var tile in tiles)
            tile.IsMissing.Value = missing.Contains(tile.Item!.Id);
        return true;
    }

    /// <summary>
    /// 選ぶマスを動かす。項目のあるマスの間だけを動く。空きのマスに当たったら、動かした向きの手前の項目を選ぶ。
    /// </summary>
    /// <param name="offset">動かす量。</param>
    private void MoveSelection(int offset)
    {
        if (ItemCount == 0)
            return;

        Message.Value = string.Empty;
        var from = SelectedIndex.Value;
        if (from < 0)
        {
            SelectedIndex.Value = Tiles.First(tile => !tile.IsEmpty).Index;
            return;
        }

        var target = Math.Clamp(from + offset, 0, Tiles.Count - 1);
        if (!Tiles[target].IsEmpty)
        {
            SelectedIndex.Value = target;
            return;
        }

        // 行の途中で終わるまとまりへ下りたときは、その行の最後の項目を選ぶ
        var step = offset > 0 ? -1 : 1;
        for (var i = target; i != from; i += step)
        {
            if (!Tiles[i].IsEmpty)
            {
                SelectedIndex.Value = i;
                return;
            }
        }
    }

    /// <summary>
    /// 選んでいる項目を、隣のマスへ動かす。
    /// </summary>
    /// <param name="item">動かす項目。受け付けたときに選んでいたもの。なければ <see langword="null"/>。</param>
    /// <param name="offset">動かす量。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask MoveItemAsync(StashItem? item, int offset, CancellationToken cancellationToken)
    {
        // 受け付けてから順番が来るまでに、ほかの操作で位置が変わっていることがあるので、今の位置から動かす
        var current = item is null || item.Id <= 0 ? null : Tiles.FirstOrDefault(tile => tile.Item?.Id == item.Id)?.Item;
        if (current is null)
            return;

        var position = Math.Clamp(current.Position + offset, 0, ItemCount - 1);
        if (position == current.Position)
            return;

        Message.Value = string.Empty;
        var moved = await TryRunAsync(() => _mediator.SendAsync(new ReorderItemCommand(current.Id, position), cancellationToken), "並べ替え");
        if (moved.Succeeded)
            SelectedIndex.Value = position;
        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// 起動を待ち行列に入れる。前の起動がまだ終わっていなければ、何もしない。
    /// </summary>
    /// <param name="item">起動する項目。受け付けたときのマスの項目。なければ <see langword="null"/>。</param>
    private void EnqueueLaunch(StashItem? item)
    {
        if (item is null || _launchPending)
            return;

        _launchPending = true;
        var shown = _shownGeneration;
        Enqueue(async ct =>
        {
            try
            {
                await LaunchAsync(item, shown, ct);
            }
            finally
            {
                _launchPending = false;
            }
        });
    }

    /// <summary>
    /// 項目を起動する。起動できたら通知し、できなければ案内を出す。
    /// </summary>
    /// <remarks>
    /// 変更の操作と同じ待ち行列で行う。先に受け付けた外す操作が終わってから、まだ登録されているかを確かめて起動するため。
    /// </remarks>
    /// <param name="item">起動する項目。</param>
    /// <param name="shown">受け付けたときの、ウィンドウを隠した回数。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask LaunchAsync(StashItem item, int shown, CancellationToken cancellationToken)
    {
        // 順番が来るまでに外された項目は起動しない。自動のタブの ID は読み込むたびに振り直すので、対象も比べる
        var tile = Tiles.FirstOrDefault(tile => tile.Item is { } i && i.Id == item.Id && i.Target == item.Target);
        if (tile is null)
            return;

        item = tile.Item!;
        // 順番を待つ間にウィンドウを隠していたら、出し直したウィンドウの選択を変えない
        if (shown == _shownGeneration)
            SelectedIndex.Value = tile.Index;
        var result = await _mediator.SendAsync(new LaunchItemCommand(item), cancellationToken);

        if (result.Succeeded)
            RefreshAutoTab(); // 履歴が変わったので、自動のタブなら読み直す

        // 起動を待つ間にウィンドウを隠していたら、出し直したウィンドウを閉じたり、古い案内を出したりしない
        if (shown != _shownGeneration)
            return;

        if (result.Succeeded)
        {
            Message.Value = string.Empty;
            _launched.OnNext(Unit.Default);
            return;
        }

        // 待つ間にタブを切り替えると、元のマスは破棄されている。破棄したマスを変えると例外になり、案内も出ない
        if (Tiles.Contains(tile))
            tile.IsMissing.Value = result.IsMissing;
        Message.Value = result.IsMissing && item.Id > 0
            ? $"「{item.DisplayName}」を開けません。{result.Reason} Delete キーか、ウィンドウの外へのドラッグで外せます。"
            : $"「{item.DisplayName}」を開けません。{result.Reason}";
    }

    /// <summary>
    /// 展開した中身から選んだ項目を起動する。起動できたら中身を閉じて通知する。
    /// </summary>
    /// <param name="item">起動する項目。</param>
    /// <returns>受け付けたら完了する。起動は待ち行列で行う。</returns>
    private ValueTask LaunchFromExpansion(StashItem item)
    {
        if (_launchPending)
            return ValueTask.CompletedTask;

        _launchPending = true;
        var shown = _shownGeneration;
        // 受け付けたときに展開していたマスと中身を覚えておき、順番が来たときと終わったときに、まだ同じかを確かめる
        var parent = _expandedTile?.Item;
        var expansion = _expandedTile?.Expansion.Value;
        Enqueue(async ct =>
        {
            try
            {
                // 先に外したマスから展開した中身なら、起動しない(元のマスからの起動と同じく、外した後は開かない)
                if (parent is null || !Tiles.Any(tile => tile.Item is { } i && i.Id == parent.Id && i.Target == parent.Target))
                    return;

                var result = await _mediator.SendAsync(new LaunchItemCommand(item), ct);
                if (result.Succeeded)
                    RefreshAutoTab();
                // 終わるまでに閉じたり別の中身を開いたりしていたら、後から開いた中身やウィンドウに結果を出さない
                if (shown != _shownGeneration || !ReferenceEquals(expansion, _expandedTile?.Expansion.Value))
                    return;

                if (result.Succeeded)
                {
                    CollapseExpansion();
                    Message.Value = string.Empty;
                    _launched.OnNext(Unit.Default);
                    return;
                }

                Message.Value = $"「{item.DisplayName}」を開けません。{result.Reason}";
            }
            finally
            {
                _launchPending = false;
            }
        });
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 項目を外し、元に戻せるように覚えておく。
    /// </summary>
    /// <param name="item">外す項目。受け付けたときに選んでいたもの。なければ <see langword="null"/>。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask UnstashAsync(StashItem? item, CancellationToken cancellationToken)
    {
        // 自動のタブの項目(ID が 0 以下)は登録していないので外さない
        if (item is null || item.Id <= 0)
            return;

        Message.Value = string.Empty;
        var removed = await RunAsync(() => _mediator.SendAsync(new UnstashItemCommand(item.Id), cancellationToken), "項目を外す操作");
        if (removed is not null)
            PushUndo(new ItemUndo(removed));

        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// 最後の操作を元に戻す。戻した先のタブを開き、戻した項目を選ぶ。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask UndoAsync(CancellationToken cancellationToken)
    {
        if (!_undo.TryPeek(out var entry))
            return;

        Message.Value = string.Empty;
        switch (entry)
        {
            case ItemUndo { Item: var item }:
                {
                    if (!Tabs.Any(tab => tab.IsManual && tab.Id == item.TabId))
                    {
                        DropUndo("タブが削除されているため、元に戻せません。");
                        return;
                    }

                    var restored = await TryRunAsync(() => _mediator.SendAsync(new RestoreItemCommand(item), cancellationToken), "元に戻す操作");
                    if (!restored.Succeeded)
                        return; // 戻せなかったときは、もう一度試せるよう残しておく

                    PopUndo();
                    _selectTabAfterLoad = item.TabId;
                    await LoadAsync(cancellationToken);
                    SelectedIndex.Value = Math.Min(item.Position, ItemCount - 1);
                    return;
                }

            case ClearUndo clear:
                {
                    var restored = await TryRunAsync(() => _mediator.SendAsync(new RestoreItemsCommand(clear.TabId, clear.Items), cancellationToken), "元に戻す操作");
                    if (!restored.Succeeded)
                        return;
                    if (!restored.Value)
                    {
                        DropUndo("タブが削除されているため、元に戻せません。");
                        return;
                    }

                    PopUndo();
                    _selectTabAfterLoad = clear.TabId;
                    await LoadAsync(cancellationToken);
                    return;
                }

            case TabUndo tabUndo:
                {
                    var restored = await TryRunAsync(() => _mediator.SendAsync(new RestoreTabCommand(tabUndo.Deleted), cancellationToken), "元に戻す操作");
                    if (!restored.Succeeded)
                        return;

                    PopUndo();
                    RetargetUndo(tabUndo.Deleted.Tab.Id, restored.Value);
                    _selectTabAfterLoad = restored.Value;
                    await LoadAsync(cancellationToken);
                    return;
                }
        }
    }

    /// <summary>
    /// 落としたものを登録するか、グリッドの中で動かす。自動のタブには登録しない。
    /// </summary>
    /// <param name="drop">落とした内容。</param>
    /// <param name="tab">落としたときに開いていたタブ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask DropAsync(StashDrop drop, TabViewModel tab, CancellationToken cancellationToken)
    {
        // マウスで操作したら、キーボードの選択は消す
        DropIndex.Value = -1;
        SelectedIndex.Value = -1;
        Message.Value = string.Empty;
        if (!Tabs.Contains(tab))
        {
            Message.Value = "タブが削除されているため、登録できません。";
            return;
        }

        // グリッドの中での並べ替えは、同じタブを開いている間だけ行う(位置は今のマスで決めるため)
        if (drop.ItemId is not null && !ReferenceEquals(tab, CurrentTab.Value))
            return;

        if (!tab.IsManual)
        {
            if (drop.ItemId is null)
                Message.Value = "このタブには登録できません。登録するタブの見出しへ落としてください。";
            return;
        }

        var count = ItemCount;
        if (drop.ItemId is { } id)
        {
            await RunAsync(() => _mediator.SendAsync(new ReorderItemCommand(id, Math.Min(drop.Index, count - 1)), cancellationToken), "並べ替え");
        }
        else
        {
            var stashed = await TryRunAsync(() => _mediator.SendAsync(new StashItemsCommand(tab.Id, drop.Targets, drop.Index), cancellationToken), "登録");
            if (stashed is { Succeeded: true, Value: 0 })
            {
                // 何も変わっていないので、読み込み直さない
                Message.Value = "登録できるファイル、フォルダ、URL がありませんでした。";
                return;
            }
        }

        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// タブを開く。
    /// </summary>
    /// <param name="tab">開くタブ。</param>
    private void SelectTab(TabViewModel tab)
    {
        // 開いているタブを選び直したときも、利用者が選んだものとして数え、待っている初期のタブの選び直しで上書きしない
        _tabSelections++;
        if (ReferenceEquals(tab, CurrentTab.Value) || !Tabs.Contains(tab))
            return;

        CollapseExpansion();
        SelectedIndex.Value = -1;
        Message.Value = string.Empty;

        // マスを空にすると入力欄ごと消えるので、書いている途中のメモは先に保存する
        CommitEditingMemo();
        CurrentTab.Value = tab;
        // 読み込みの途中なら、前のタブの結果を新しいタブの見出しの下に出さないよう、その結果を捨てる
        _generation++;
        // 読み込みが終わるまで、前のタブのマスを新しいタブの見出しの下で触れないよう、マスを空にしておく
        Rebuild([], tab);
        Enqueue(ct => new ValueTask(LoadAsync(ct)));
    }

    /// <summary>
    /// タブを末尾に追加して開き、名前を変え始める。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask AddTabAsync(CancellationToken cancellationToken)
    {
        Message.Value = string.Empty;
        var added = await RunAsync(() => _mediator.SendAsync(new AddTabCommand(string.Empty), cancellationToken), "タブの追加");
        if (added is null)
            return;

        _selectTabAfterLoad = added.Id;
        _renameTabAfterLoad = added.Id;
        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// タブの名前を変え始める。自動のタブは変えない。
    /// </summary>
    /// <param name="tab">タブ。</param>
    private void BeginRename(TabViewModel tab)
    {
        if (!tab.IsManual)
            return;

        // 見出しや「+」はフォーカスを取らず、入力欄からフォーカスが外れないので、打っている途中の名前はここで確定する
        foreach (var other in Tabs.Where(other => !ReferenceEquals(other, tab)).ToList())
            CommitRename(other);
        tab.EditingName.Value = tab.Name.Value;
        tab.IsEditing.Value = true;
    }

    /// <summary>
    /// 項目のメモを書き始める。ほかの項目で書いている途中のメモは確定しない。
    /// </summary>
    /// <param name="tile">マス。</param>
    private void BeginMemo(StashTileViewModel tile)
    {
        if (tile.Item is not { } item)
            return;

        SelectedIndex.Value = -1;
        CollapseExpansion();
        foreach (var other in Tiles.Where(other => !ReferenceEquals(other, tile)))
            other.IsEditingMemo.Value = false;

        // 保存できなかった入力があれば、その続きから書く。やめたら捨てる
        tile.EditingMemo.Value = _unsavedMemos.Remove(item.Id, out var unsaved) ? unsaved : LatestMemo(item);
        tile.KeepsMemoSelection.Value = false;
        tile.IsEditingMemo.Value = true;
    }

    /// <summary>
    /// 書いている途中のメモがあれば保存する。
    /// </summary>
    private void CommitEditingMemo()
    {
        if (Tiles.FirstOrDefault(tile => tile.IsEditingMemo.Value) is { } editing)
            CommitMemo(editing);
    }

    /// <summary>
    /// 書いたメモを保存し、タブを読み直す。変わっていなければ保存しない。
    /// </summary>
    /// <param name="tile">マス。</param>
    private void CommitMemo(StashTileViewModel tile)
    {
        if (!tile.IsEditingMemo.Value || tile.Item is not { } item)
            return;

        tile.IsEditingMemo.Value = false;
        var text = tile.EditingMemo.Value;
        var memo = SetItemMemoCommandHandler.Normalize(text);

        // 確定したので、前に保存できなかった入力は、書き込むかどうかにかかわらず戻さない
        _unsavedMemos.Remove(item.Id);

        // 保存を待っているメモがあれば、表示のメモは古いので、そちらと比べる
        if (memo == LatestMemo(item))
            return;

        var commit = ++_memoCommits;
        _pendingMemos[item.Id] = (memo, commit, false);

        // 保存し直すときに、前の失敗の案内を残さない
        Message.Value = string.Empty;

        Enqueue(async ct =>
        {
            var saved = await TryRunAsync(() => _mediator.SendAsync(new SetItemMemoCommand(item.Id, memo), ct), "メモの保存");

            // 同じ項目を後から確定していたら、その値を残す
            if (_pendingMemos.TryGetValue(item.Id, out var pending) && pending.Commit == commit)
            {
                if (saved is { Succeeded: true, Value: true })
                {
                    // 読み直して表示に出るまで覚えておく
                    _pendingMemos[item.Id] = (memo, commit, true);
                }
                else if (saved.Succeeded)
                {
                    // 保存を待つ間に、外したり、同じ対象のある別のタブへ移動したりして、項目がなくなっていた
                    _pendingMemos.Remove(item.Id);
                    Message.Value = $"「{item.DisplayName}」がなくなっていたため、メモを保存できませんでした。";
                }
                else
                {
                    // 表示のメモが正しいので外し、次の読み込みで、入力した文のまま編集を続ける
                    _pendingMemos.Remove(item.Id);
                    _unsavedMemos[item.Id] = text;
                }
            }

            await LoadAsync(ct);
        });
    }

    /// <summary>
    /// 項目の、最後に確定したメモを返す。
    /// </summary>
    /// <param name="item">項目。</param>
    /// <returns>まだ表示に出ていないメモがあればそれ。なければ、表示しているメモ。</returns>
    private string LatestMemo(StashItem item) =>
        _pendingMemos.TryGetValue(item.Id, out var pending) ? pending.Memo : item.Memo;

    /// <summary>
    /// タブの名前を確定する。空白だけなら元の名前に戻す。
    /// </summary>
    /// <param name="tab">タブ。</param>
    private void CommitRename(TabViewModel tab)
    {
        if (!tab.IsEditing.Value)
            return;

        tab.IsEditing.Value = false;
        var name = tab.EditingName.Value.Trim();
        if (name.Length == 0 || name == tab.Name.Value)
            return;

        // すぐ見出しに反映し、保存できなかったら読み直して戻す
        tab.Name.Value = TabRows.Normalize(name);
        Enqueue(async ct =>
        {
            var renamed = await TryRunAsync(() => _mediator.SendAsync(new RenameTabCommand(tab.Id, name), ct), "名前の変更");
            if (!renamed.Succeeded || !renamed.Value)
            {
                await LoadAsync(ct);
                return;
            }

            _tabsChanged.OnNext(Unit.Default);

            // 保存を待つ間に、先に始まっていた読み込みが古い名前に戻していることがあるので、保存した名前に合わせ直す
            if (!tab.IsEditing.Value)
                tab.Name.Value = TabRows.Normalize(name);
        });
    }

    /// <summary>
    /// タブを左右へ動かす。利用者のタブの間だけを動く。
    /// </summary>
    /// <param name="tab">タブ。</param>
    /// <param name="offset">動かす量。</param>
    private void MoveTab(TabViewModel tab, int offset)
    {
        if (!tab.IsManual)
            return;

        // 動かす先は、順番が来たときの並びで決める。続けて動かしたときに、前の移動を数に入れるため
        Enqueue(async ct =>
        {
            var manual = Tabs.Where(t => t.IsManual).ToList();
            var current = manual.IndexOf(tab);
            if (current < 0)
                return;
            var position = Math.Clamp(current + offset, 0, manual.Count - 1);
            if (position == current)
                return;

            await RunAsync(() => _mediator.SendAsync(new ReorderTabCommand(tab.Id, position), ct), "タブの並べ替え");
            await LoadAsync(ct);
        });
    }

    /// <summary>
    /// タブの項目をすべて外し、元に戻せるように覚えておく。
    /// </summary>
    /// <param name="tab">タブ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask ClearTabAsync(TabViewModel tab, CancellationToken cancellationToken)
    {
        Message.Value = string.Empty;
        var removed = await RunAsync(() => _mediator.SendAsync(new ClearTabCommand(tab.Id), cancellationToken), "すべて外す操作");
        if (removed is { Count: > 0 })
            PushUndo(new ClearUndo(tab.Id, tab.Name.Value, removed));

        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// タブを項目ごと消し、元に戻せるように覚えておく。
    /// </summary>
    /// <param name="tab">タブ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask DeleteTabAsync(TabViewModel tab, CancellationToken cancellationToken)
    {
        Message.Value = string.Empty;
        var deleted = await RunAsync(() => _mediator.SendAsync(new DeleteTabCommand(tab.Id), cancellationToken), "タブの削除");
        if (deleted is not null)
            PushUndo(new TabUndo(deleted));

        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// タブの見出しへ落としたものを受け取る。項目はそのタブへ送り、ファイルなどは末尾に登録し、見出しはその位置へ動かす。
    /// </summary>
    /// <param name="drop">落とした内容。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask TabDropAsync(TabDrop drop, CancellationToken cancellationToken)
    {
        if (!drop.Tab.IsManual)
            return;

        Message.Value = string.Empty;
        if (drop.TabId is { } tabId)
        {
            var position = Tabs.Where(tab => tab.IsManual).ToList().IndexOf(drop.Tab);
            if (position < 0 || tabId == drop.Tab.Id)
                return;
            await RunAsync(() => _mediator.SendAsync(new ReorderTabCommand(tabId, position), cancellationToken), "タブの並べ替え");
            await LoadAsync(cancellationToken);
            return;
        }

        if (drop.ItemId is { } itemId)
        {
            if (Tiles.FirstOrDefault(tile => tile.Item?.Id == itemId) is { } tile)
                await SendToTabAsync(tile, drop.Tab, cancellationToken);
            return;
        }

        var stashed = await TryRunAsync(() => _mediator.SendAsync(new StashItemsCommand(drop.Tab.Id, drop.Targets, int.MaxValue), cancellationToken), "登録");
        if (stashed is { Succeeded: true, Value: 0 })
        {
            Message.Value = "登録できるファイル、フォルダ、URL がありませんでした。";
            return;
        }

        if (stashed.Succeeded)
            Message.Value = $"「{drop.Tab.Name.Value}」に{stashed.Value}件を登録しました。";
        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// マスの項目を別のタブへ送る。利用者のタブの項目は動かし、自動のタブの項目は登録する。
    /// </summary>
    /// <param name="tile">マス。</param>
    /// <param name="tab">送る先のタブ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask SendToTabAsync(StashTileViewModel tile, TabViewModel tab, CancellationToken cancellationToken)
    {
        // 受け付けてから順番が来るまでに読み直していることがある(自動のタブは起動のたびに読み直す)ので、今のマスから同じ ID の項目を探す。
        // 手動の項目の ID は一意で、自動の項目の ID は種類と対象ごとに固定なので、別のタブの同じ対象を取り違えない
        if (tile.Item is not { } requested || !tab.IsManual)
            return;
        var item = Tiles.Select(t => t.Item).FirstOrDefault(i => i is not null && i.Id == requested.Id);
        if (item is null)
            return;

        CollapseExpansion();
        Message.Value = string.Empty;
        if (item.Id > 0)
        {
            if (item.TabId == tab.Id)
                return;
            var moved = await TryRunAsync(() => _mediator.SendAsync(new MoveItemToTabCommand(item.Id, tab.Id), cancellationToken), "タブへの移動");
            if (moved is { Succeeded: true, Value: true })
                Message.Value = $"「{item.DisplayName}」を「{tab.Name.Value}」へ移動しました。";
        }
        else
        {
            var added = await TryRunAsync(() => _mediator.SendAsync(new AddToTabCommand(tab.Id, item.Kind, item.Target, item.DisplayName), cancellationToken), "登録");
            if (added.Succeeded)
            {
                Message.Value = added.Value
                    ? $"「{item.DisplayName}」を「{tab.Name.Value}」に登録しました。"
                    : $"「{item.DisplayName}」は「{tab.Name.Value}」にすでにあります。";
            }
        }

        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// マウスをマスの上にしばらく置いたときに、フォルダなら中身を展開し、ほかのマスなら展開した中身を閉じる。
    /// </summary>
    /// <param name="tile">マス。グリッドの外なら <see langword="null"/>。</param>
    private void OnHover(StashTileViewModel? tile)
    {
        if (tile is null || ReferenceEquals(tile, _expandedTile))
            return;

        if (tile.CanExpand)
            Expand(tile);
        else
            CollapseExpansion();
    }

    /// <summary>
    /// 展開した中身を、破棄せずに今のマスから外す。マスを作り直す前に呼ぶ。
    /// </summary>
    /// <returns>展開していた項目と中身。展開していなければ <see langword="null"/>。</returns>
    private (StashItem Parent, FolderExpansionViewModel Expansion)? DetachExpansion()
    {
        if (_expandedTile is not { Item: { } parent } tile || tile.Expansion.Value is not { } expansion)
        {
            CollapseExpansion();
            return null;
        }

        _expandedTile = null;
        tile.IsExpanded.Value = false;
        tile.Expansion.Value = null;
        return (parent, expansion);
    }

    /// <summary>
    /// 外しておいた中身を、同じ項目(ID と対象が同じ)の新しいマスに付け直す。そのマスがなければ中身を閉じる。
    /// </summary>
    /// <param name="parent">展開していた項目。</param>
    /// <param name="expansion">展開していた中身。</param>
    private void AttachExpansion(StashItem parent, FolderExpansionViewModel expansion)
    {
        var tile = Tiles.FirstOrDefault(tile => tile.Item is { } item && item.Id == parent.Id && item.Target == parent.Target);
        if (tile is null)
        {
            expansion.Dispose();
            _isExpanded.Value = false;
            return;
        }

        tile.Expansion.Value = expansion;
        tile.IsExpanded.Value = true;
        _expandedTile = tile;
        UpdateExpansionKeys();
    }

    /// <summary>
    /// 展開した一覧でキーを受け取るかを決める。選んでいるマスを展開しているか、どのマスも選んでいないときだけ受け取る。
    /// マウスを乗せて別のマスを展開しても、キー(Enter など)は選んでいるマスに向けたままにするため。
    /// </summary>
    private void UpdateExpansionKeys() =>
        _isExpanded.Value = _expandedTile is { } tile && (SelectedIndex.Value < 0 || tile.Index == SelectedIndex.Value);

    /// <summary>
    /// フォルダの中身を展開する。
    /// </summary>
    /// <param name="tile">フォルダのマス。</param>
    private void Expand(StashTileViewModel tile)
    {
        if (tile.Item is not { Kind: StashItemKind.Folder } item || !Tiles.Contains(tile))
            return;

        CollapseExpansion();
        var expansion = new FolderExpansionViewModel(_mediator, LaunchFromExpansion);
        tile.Expansion.Value = expansion;
        tile.IsExpanded.Value = true;
        _expandedTile = tile;
        UpdateExpansionKeys();
        _ = expansion.OpenAsync(item.Target);
    }

    /// <summary>
    /// 元に戻せる操作を覚え、ボタンの文字を合わせる。
    /// </summary>
    /// <param name="entry">元に戻せる操作。</param>
    private void PushUndo(UndoEntry entry)
    {
        _undo.Push(entry);
        UpdateUndoText();
    }

    /// <summary>
    /// 戻した操作を忘れ、ボタンの文字を合わせる。
    /// </summary>
    private void PopUndo()
    {
        _undo.Pop();
        UpdateUndoText();
    }

    /// <summary>
    /// 戻したタブは新しい ID で作り直すので、残りの元に戻す操作のうち、消す前のタブを指すものを新しい ID に合わせる。
    /// </summary>
    /// <param name="oldTabId">消す前のタブの ID。</param>
    /// <param name="newTabId">戻したタブの ID。</param>
    private void RetargetUndo(long oldTabId, long newTabId)
    {
        // Stack の列挙は新しい順なので、逆にして古い順に積み直す
        var entries = _undo.Reverse().Select(entry => entry switch
        {
            ItemUndo undo when undo.Item.TabId == oldTabId => new ItemUndo(undo.Item with { TabId = newTabId }),
            ClearUndo undo when undo.TabId == oldTabId => undo with { TabId = newTabId },
            _ => entry,
        }).ToList();
        _undo.Clear();
        foreach (var entry in entries)
            _undo.Push(entry);
    }

    /// <summary>
    /// 戻せなくなった操作を忘れ、理由を案内に出す。その前の操作は、続けて戻せる。
    /// </summary>
    /// <param name="reason">理由。</param>
    private void DropUndo(string reason)
    {
        PopUndo();
        Message.Value = reason;
    }

    /// <summary>
    /// 変更の操作を待ち行列に入れる。ほかの変更の操作が終わってから、受け付けた順に行う。
    /// </summary>
    /// <param name="edit">変更の操作。</param>
    private void Enqueue(Func<CancellationToken, ValueTask> edit)
    {
        _pendingEdits++;
        _isIdle.Value = false;
        _edits.OnNext(edit);
    }

    /// <summary>
    /// 待ち行列の操作を1つ行い、残りがなくなったら空いたことを知らせる。
    /// </summary>
    /// <param name="edit">操作。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask RunEditAsync(Func<CancellationToken, ValueTask> edit, CancellationToken cancellationToken)
    {
        try
        {
            await edit(cancellationToken);
        }
        finally
        {
            _pendingEdits--;
            _isIdle.Value = _pendingEdits == 0;
        }
    }

    /// <summary>
    /// 変更の要求を送る。データベースの失敗は案内に出し、例外を外へ出さない。
    /// </summary>
    /// <typeparam name="T">結果の型。</typeparam>
    /// <param name="send">要求を送る処理。</param>
    /// <param name="operation">案内に出す操作の名前。</param>
    /// <returns>結果。失敗したときは既定値。</returns>
    private async ValueTask<T?> RunAsync<T>(Func<ValueTask<T>> send, string operation) =>
        (await TryRunAsync(send, operation)).Value;

    /// <summary>
    /// 変更の要求を送り、成否も返す。データベースの失敗は案内に出し、例外を外へ出さない。
    /// </summary>
    /// <typeparam name="T">結果の型。</typeparam>
    /// <param name="send">要求を送る処理。</param>
    /// <param name="operation">案内に出す操作の名前。</param>
    /// <returns>成否と結果。失敗したときの結果は既定値。</returns>
    private async ValueTask<(bool Succeeded, T? Value)> TryRunAsync<T>(Func<ValueTask<T>> send, string operation)
    {
        try
        {
            return (true, await send());
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "{Operation}に失敗しました。", operation);
            Message.Value = $"{operation}に失敗しました。ログを確かめてください。";
            return (false, default);
        }
    }

    /// <summary>
    /// 「元に戻す」のボタンの文字を、次に戻すものに合わせる。
    /// </summary>
    private void UpdateUndoText() =>
        UndoText.Value = _undo.TryPeek(out var next) ? next.Text : string.Empty;

    /// <summary>
    /// 元に戻せる操作。
    /// </summary>
    /// <param name="Text">「元に戻す」のボタンに出す文字。</param>
    private abstract record UndoEntry(string Text);

    /// <summary>
    /// 1件を外した操作。
    /// </summary>
    /// <param name="Item">外した項目(元のタブと位置を含む)。</param>
    private sealed record ItemUndo(StashItem Item) : UndoEntry($"「{Item.DisplayName}」を元に戻す");

    /// <summary>
    /// タブの項目をすべて外した操作。
    /// </summary>
    /// <param name="TabId">項目をすべて外したタブの ID。</param>
    /// <param name="TabName">項目をすべて外したタブの名前。</param>
    /// <param name="Items">外した項目(元の位置を含む)。</param>
    private sealed record ClearUndo(long TabId, string TabName, IReadOnlyList<StashItem> Items)
        : UndoEntry($"「{TabName}」の{Items.Count}件を元に戻す");

    /// <summary>
    /// タブの削除。
    /// </summary>
    /// <param name="Deleted">消したタブと項目。</param>
    private sealed record TabUndo(DeletedTab Deleted) : UndoEntry($"タブ「{Deleted.Tab.Name}」を元に戻す");
}
