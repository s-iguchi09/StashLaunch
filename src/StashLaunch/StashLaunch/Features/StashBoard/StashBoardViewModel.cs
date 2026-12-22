using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.Collections.ObjectModel;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// ドラッグを落としたときの内容。
/// </summary>
/// <param name="Index">落としたマスの位置。</param>
/// <param name="Targets">外から落としたファイル、フォルダ、URL。グリッドの中の並べ替えか、登録できるものが無ければ空。</param>
/// <param name="ItemId">グリッドの中で動かした項目の ID。外からなら <see langword="null"/>。</param>
public sealed record StashDrop(int Index, IReadOnlyList<string> Targets, long? ItemId);

/// <summary>
/// Stash のグリッドの ViewModel。登録、起動、解除、元に戻す、並べ替えを受け付ける。
/// </summary>
public sealed class StashBoardViewModel : IDisposable
{
    /// <summary>グリッドの列の数。</summary>
    public const int Columns = 6;

    /// <summary>スクロールせずに見える行の数。</summary>
    public const int VisibleRows = 3;

    /// <summary>要求の送り先。</summary>
    private readonly IMediator _mediator;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<StashBoardViewModel> _logger;

    /// <summary>
    /// 外した項目。新しいものが上。ボタンも <c>Ctrl + Z</c> も上から戻す。
    /// 外した順の逆に戻すので、外したときの位置をそのまま使える。
    /// </summary>
    private readonly Stack<StashItem> _removed = new();

    /// <summary>
    /// 変更の操作(登録、移動、解除、復元)と起動の待ち行列。ボタン、キー、ドラッグのどれから来ても、
    /// 受け付けた順に 1 つずつ行う。対象の項目は受け付けたときに決めておく。
    /// </summary>
    private readonly Subject<Func<CancellationToken, ValueTask>> _edits = new();

    /// <summary>待ち行列に、終わっていない操作が無いかどうか。</summary>
    private readonly ReactiveProperty<bool> _isIdle = new(true);

    /// <summary>待ち行列にある、終わっていない操作の数。</summary>
    private int _pendingEdits;

    /// <summary>起動できたことの通知。</summary>
    private readonly Subject<Unit> _launched = new();

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>読み込みの世代。古い読み込みの結果を捨てるために使う。</summary>
    private int _generation;

    /// <summary>リンク切れの確認の連番。最後に始めた確認の結果だけを反映するために使う。</summary>
    private int _missingSequence;

    /// <summary>起動を待ち行列に入れてから、終わるまでの間かどうか。続けて押されても、二重に起動しないために使う。</summary>
    private bool _launchPending;

    /// <summary>窓を隠した回数。起動を受け付けた後に窓を隠していたら、その結果を窓に反映しないために使う。</summary>
    private int _shownGeneration;

    /// <summary>読み込みに失敗したときの案内。</summary>
    private const string LoadFailedMessage = "Stash の内容を読み込めませんでした。ログを確かめてください。";

    /// <summary>最後の読み込みに失敗したかどうか。失敗していたら、次に窓を隠すときに読み直す。</summary>
    private bool _loadFailed;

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
        _isIdle.AddTo(ref _disposables);
        _edits.AddTo(ref _disposables);
        _edits.SubscribeAwait(RunEditAsync, AwaitOperation.Sequential).AddTo(ref _disposables);
        SelectedIndex = new BindableReactiveProperty<int>(-1).AddTo(ref _disposables);
        DropIndex = new BindableReactiveProperty<int>(-1).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        UndoText = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);

        var keys = canUseKeys.Replay(1).RefCount();
        LaunchCommand = new ReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        LaunchCommand.Subscribe(tile => EnqueueLaunch(tile?.Item)).AddTo(ref _disposables);

        LaunchSelectedCommand = keys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        LaunchSelectedCommand.Subscribe(_ => EnqueueLaunch(SelectedTile?.Item)).AddTo(ref _disposables);

        MoveSelectionCommand = keys.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectionCommand.Subscribe(MoveSelection).AddTo(ref _disposables);

        MoveSelectedItemCommand = keys.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectedItemCommand
            .Subscribe(offset =>
            {
                var item = SelectedTile?.Item;
                Enqueue(ct => MoveItemAsync(item, offset, ct));
            })
            .AddTo(ref _disposables);

        UnstashSelectedCommand = keys.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        UnstashSelectedCommand
            .Subscribe(_ =>
            {
                var item = SelectedTile?.Item;
                Enqueue(ct => UnstashAsync(item, ct));
            })
            .AddTo(ref _disposables);

        UnstashCommand = new ReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        UnstashCommand
            .Subscribe(tile =>
            {
                // マウスで操作したら、キーボードの選択は消す
                SelectedIndex.Value = -1;
                var item = tile.Item;
                Enqueue(ct => UnstashAsync(item, ct));
            })
            .AddTo(ref _disposables);

        // Ctrl + Z は、元に戻せるものがあるときだけ受け取り、無ければ検索欄の「元に戻す」に譲る
        var hasRemoved = UndoText.Select(text => text.Length > 0);
        // ボタンは戻す項目の名前を示すので、示しているものが変わりうる間(操作が終わるまで)は押せないようにする
        UndoCommand = hasRemoved.CombineLatest(_isIdle, (a, b) => a && b).ToReactiveCommand<Unit>(false).AddTo(ref _disposables);
        UndoCommand.Subscribe(_ => Enqueue(UndoAsync)).AddTo(ref _disposables);
        // Ctrl + Z もボタンと同じく、操作が終わってから受け付ける。終わる前に受け付けると、先の解除が失敗したときに、前に外した別の項目を戻してしまう
        UndoByKeyCommand = keys.CombineLatest(hasRemoved, _isIdle, (a, b, c) => a && b && c).ToReactiveCommand<Unit>(false).AddTo(ref _disposables);
        UndoByKeyCommand.Subscribe(_ => Enqueue(UndoAsync)).AddTo(ref _disposables);

        DragOverCommand = new ReactiveCommand<int>().AddTo(ref _disposables);
        DragOverCommand.Subscribe(index => DropIndex.Value = index).AddTo(ref _disposables);

        DropCommand = new ReactiveCommand<StashDrop>().AddTo(ref _disposables);
        DropCommand.Subscribe(drop => Enqueue(ct => DropAsync(drop, ct))).AddTo(ref _disposables);

        SelectedIndex.Subscribe(index =>
        {
            foreach (var tile in Tiles)
                tile.IsSelected.Value = tile.Index == index;
        }).AddTo(ref _disposables);
        DropIndex.Subscribe(index =>
        {
            foreach (var tile in Tiles)
                tile.IsDropTarget.Value = tile.Index == index;
        }).AddTo(ref _disposables);
    }

    /// <summary>グリッドのマス。項目のあるマスのあとに空きのマスが続く。</summary>
    public ObservableCollection<StashTileViewModel> Tiles { get; } = [];

    /// <summary>キーボードで選んでいるマスの位置。選んでいなければ -1。</summary>
    public BindableReactiveProperty<int> SelectedIndex { get; }

    /// <summary>ドラッグ中に、落とすと置かれるマスの位置。ドラッグしていなければ -1。</summary>
    public BindableReactiveProperty<int> DropIndex { get; }

    /// <summary>起動に失敗したときなどに出す案内。無ければ空。</summary>
    public BindableReactiveProperty<string> Message { get; }

    /// <summary>「元に戻す」のボタンに出す文字。戻せるものが無ければ空。</summary>
    public BindableReactiveProperty<string> UndoText { get; }

    /// <summary>起動できたことの通知。窓を隠すのに使う。</summary>
    public Observable<Unit> Launched => _launched;

    /// <summary>マスをクリックして起動するコマンド。</summary>
    public ReactiveCommand<StashTileViewModel> LaunchCommand { get; }

    /// <summary>選んでいるマスを起動するコマンド(<c>Enter</c>)。</summary>
    public ReactiveCommand<Unit> LaunchSelectedCommand { get; }

    /// <summary>選ぶマスを動かすコマンド。引数は動かす量(左右は ±1、上下は ±列の数)。</summary>
    public ReactiveCommand<int> MoveSelectionCommand { get; }

    /// <summary>選んでいる項目を動かすコマンド(<c>Ctrl + 矢印</c>)。引数は動かす量。</summary>
    public ReactiveCommand<int> MoveSelectedItemCommand { get; }

    /// <summary>選んでいる項目を外すコマンド(<c>Delete</c>)。</summary>
    public ReactiveCommand<Unit> UnstashSelectedCommand { get; }

    /// <summary>指定のマスの項目を外すコマンド(窓の外へのドラッグ)。</summary>
    public ReactiveCommand<StashTileViewModel> UnstashCommand { get; }

    /// <summary>最後に外した項目を元の位置へ戻すコマンド(ボタン)。</summary>
    public ReactiveCommand<Unit> UndoCommand { get; }

    /// <summary>最後に外した項目を元の位置へ戻すコマンド(<c>Ctrl + Z</c>)。</summary>
    public ReactiveCommand<Unit> UndoByKeyCommand { get; }

    /// <summary>ドラッグ中に、落とす先のマスが変わったことを受け取るコマンド。引数はマスの位置か -1。</summary>
    public ReactiveCommand<int> DragOverCommand { get; }

    /// <summary>ドラッグを落としたことを受け取るコマンド。</summary>
    public ReactiveCommand<StashDrop> DropCommand { get; }

    /// <summary>選んでいるマス。選んでいなければ <see langword="null"/>。</summary>
    private StashTileViewModel? SelectedTile =>
        SelectedIndex.Value >= 0 && SelectedIndex.Value < Tiles.Count ? Tiles[SelectedIndex.Value] : null;

    /// <summary>項目の数。</summary>
    private int ItemCount => Tiles.Count(tile => !tile.IsEmpty);

    /// <summary>
    /// 項目を読み込み直し、マスを作り直す。リンク切れとアイコンは、待たずにあとから順に反映する。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>読み込みの完了。</returns>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var generation = ++_generation;
        IReadOnlyList<StashItem> items;
        try
        {
            items = await _mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // ネイティブの SQLite が読み込めないときなども含め、失敗を覚えておいて後で読み直す
            _logger.LogError(ex, "Stash の項目を読み込めませんでした。");
            if (generation != _generation)
                return;

            // 古いマスを残すと、外したはずの項目を起動できてしまうので、空にする
            _loadFailed = true;
            Rebuild([]);
            Message.Value = LoadFailedMessage;
            return;
        }

        if (generation != _generation)
            return;

        // 前の読み込みの失敗の案内が残っていれば消す。登録の失敗などのほかの案内は残す
        if (_loadFailed && Message.Value == LoadFailedMessage)
            Message.Value = string.Empty;
        _loadFailed = false;

        Rebuild(items);

        // リンク切れとアイコンは時間がかかることがある(ネットワークの場所など)ので待たない。
        // 待つと、変更の操作の待ち行列がその間止まる
        _ = DecorateAsync(Tiles.Where(tile => !tile.IsEmpty).ToList(), generation);
    }

    /// <summary>
    /// 窓を隠すときに、選択と案内を消す。リンク切れの状態は、次に開くときのために調べ直す。前の読み込みに失敗していたら読み直す。
    /// </summary>
    /// <remarks>
    /// マスは作り直さない。作り直すと UI スレッドがしばらく塞がり、すぐ次に押したホットキーの受信が遅れる。
    /// </remarks>
    public void Reset()
    {
        _shownGeneration++;
        SelectedIndex.Value = -1;
        DropIndex.Value = -1;
        Message.Value = string.Empty;
        if (_loadFailed)
        {
            // 前に読み込めなかったときは、次に出すときのために読み直す
            _ = LoadAsync();
            return;
        }

        _ = DecorateAsync(Tiles.Where(tile => !tile.IsEmpty).ToList(), _generation);
    }

    /// <summary>
    /// リンク切れを調べ直し、まだ無いアイコンを取得してマスに反映する。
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
    /// 渡されたマスについて、リンク切れを調べ直し、まだ無いアイコンを順に取得して反映する。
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
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose()
    {
        foreach (var tile in Tiles)
            tile.Dispose();
        _disposables.Dispose();
    }

    /// <summary>
    /// 項目からマスを作り直す。空きのマスを足して、少なくとも見える行を埋める。
    /// </summary>
    /// <param name="items">並び順の項目。</param>
    private void Rebuild(IReadOnlyList<StashItem> items)
    {
        foreach (var tile in Tiles)
            tile.Dispose();
        Tiles.Clear();

        // 項目の後ろに、落とす先にできる空きのマスを 1 つ以上置き、行の終わりまで埋める
        var cells = Math.Max(Columns * VisibleRows, (items.Count / Columns + 1) * Columns);
        for (var i = 0; i < cells; i++)
        {
            var tile = new StashTileViewModel(i, i < items.Count ? items[i] : null);
            tile.IsSelected.Value = i == SelectedIndex.Value;
            Tiles.Add(tile);
        }

        if (SelectedIndex.Value >= items.Count)
            SelectedIndex.Value = items.Count - 1;
    }

    /// <summary>
    /// 選ぶマスを動かす。項目のあるマスの範囲から出ない。
    /// </summary>
    /// <param name="offset">動かす量。</param>
    private void MoveSelection(int offset)
    {
        var count = ItemCount;
        if (count == 0)
            return;

        SelectedIndex.Value = SelectedIndex.Value < 0 ? 0 : Math.Clamp(SelectedIndex.Value + offset, 0, count - 1);
        Message.Value = string.Empty;
    }

    /// <summary>
    /// 選んでいる項目を、隣のマスへ動かす。
    /// </summary>
    /// <param name="item">動かす項目。受け付けたときに選んでいたもの。無ければ <see langword="null"/>。</param>
    /// <param name="offset">動かす量。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask MoveItemAsync(StashItem? item, int offset, CancellationToken cancellationToken)
    {
        // 受け付けてから順番が来るまでに、ほかの操作で位置が変わっていることがあるので、今の位置から動かす
        var current = item is null ? null : Tiles.FirstOrDefault(tile => tile.Item?.Id == item.Id)?.Item;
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
    /// <param name="item">起動する項目。受け付けたときのマスの項目。無ければ <see langword="null"/>。</param>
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
    /// 変更の操作と同じ待ち行列で行う。先に受け付けた解除が終わってから、まだ登録されているかを確かめて起動するため。
    /// </remarks>
    /// <param name="item">起動する項目。</param>
    /// <param name="shown">受け付けたときの、窓を隠した回数。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask LaunchAsync(StashItem item, int shown, CancellationToken cancellationToken)
    {
        // 順番が来るまでに外された項目は起動しない
        var tile = Tiles.FirstOrDefault(tile => tile.Item?.Id == item.Id);
        if (tile is null)
            return;

        item = tile.Item!;
        // 順番を待つ間に窓を隠していたら、出し直した窓の選択を変えない
        if (shown == _shownGeneration)
            SelectedIndex.Value = tile.Index;
        var result = await _mediator.SendAsync(new LaunchItemCommand(item), cancellationToken);

        // 起動を待つ間に窓を隠していたら、出し直した窓を閉じたり、古い案内を出したりしない
        if (shown != _shownGeneration)
            return;

        if (result.Succeeded)
        {
            Message.Value = string.Empty;
            _launched.OnNext(Unit.Default);
            return;
        }

        tile.IsMissing.Value = result.IsMissing;
        Message.Value = result.IsMissing
            ? $"「{item.DisplayName}」を開けません。{result.Reason} Delete キーか、窓の外へのドラッグで外せます。"
            : $"「{item.DisplayName}」を開けません。{result.Reason}";
    }

    /// <summary>
    /// 項目を外し、元に戻せるように覚えておく。
    /// </summary>
    /// <param name="item">外す項目。受け付けたときに選んでいたもの。無ければ <see langword="null"/>。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask UnstashAsync(StashItem? item, CancellationToken cancellationToken)
    {
        if (item is null)
            return;

        Message.Value = string.Empty;
        var removed = await RunAsync(() => _mediator.SendAsync(new UnstashItemCommand(item.Id), cancellationToken), "解除");
        if (removed is not null)
        {
            _removed.Push(removed);
            UpdateUndoText();
        }

        await LoadAsync(cancellationToken);
    }

    /// <summary>
    /// 最後に外した項目を元の位置へ戻し、選んだ状態にする。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask UndoAsync(CancellationToken cancellationToken)
    {
        if (!_removed.TryPeek(out var item))
            return;

        Message.Value = string.Empty;
        var restored = await TryRunAsync(() => _mediator.SendAsync(new RestoreItemCommand(item), cancellationToken), "復元");
        if (!restored.Succeeded)
            return; // 戻せなかったときは、もう一度試せるよう残しておく

        _removed.Pop();
        UpdateUndoText();
        await LoadAsync(cancellationToken);
        SelectedIndex.Value = Math.Min(item.Position, ItemCount - 1);
    }

    /// <summary>
    /// 落としたものを登録するか、グリッドの中で動かす。
    /// </summary>
    /// <param name="drop">落とした内容。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask DropAsync(StashDrop drop, CancellationToken cancellationToken)
    {
        // マウスで操作したら、キーボードの選択は消す
        DropIndex.Value = -1;
        SelectedIndex.Value = -1;
        Message.Value = string.Empty;
        var count = ItemCount;
        if (drop.ItemId is { } id)
        {
            await RunAsync(() => _mediator.SendAsync(new ReorderItemCommand(id, Math.Min(drop.Index, count - 1)), cancellationToken), "並べ替え");
        }
        else
        {
            var stashed = await TryRunAsync(() => _mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, drop.Targets, drop.Index), cancellationToken), "登録");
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
    /// 窓の外から受け取った変更(右クリックメニューからの登録など)を、ほかの変更の操作と同じ待ち行列で行う。UI スレッドで呼ぶ。
    /// </summary>
    /// <remarks>
    /// グリッドでの操作と順番をそろえ、表示と食い違わないようにする。変わったときは、読み込み直してから完了する。
    /// </remarks>
    /// <typeparam name="T">結果の型。</typeparam>
    /// <param name="change">変更の処理。</param>
    /// <param name="isChanged">結果から、内容が変わったかを判断する処理。</param>
    /// <returns>変更の結果。変更の処理が投げた例外は、このタスクで投げる。</returns>
    public Task<T> EnqueueExternalChangeAsync<T>(Func<CancellationToken, ValueTask<T>> change, Func<T, bool> isChanged)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(async ct =>
        {
            try
            {
                var result = await change(ct);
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
    /// 待ち行列の操作を 1 つ行い、残りが無くなったら空いたことを知らせる。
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
    /// 「元に戻す」のボタンの文字を、次に戻す項目に合わせる。
    /// </summary>
    private void UpdateUndoText() =>
        UndoText.Value = _removed.TryPeek(out var next) ? $"「{next.DisplayName}」を元に戻す" : string.Empty;
}
