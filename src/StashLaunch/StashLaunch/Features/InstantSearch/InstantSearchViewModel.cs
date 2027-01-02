using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索欄に文字を打ったときに出る、検索の結果の一覧。
/// </summary>
public sealed class InstantSearchViewModel : IDisposable
{
    /// <summary>一覧に出す件数の上限。</summary>
    public const int MaxResults = 20;

    /// <summary>要求の送り先。</summary>
    private readonly IMediator _mediator;

    /// <summary>Stash を変える処理を、グリッドの操作と同じ順番待ちで行う処理。</summary>
    private readonly Func<Func<CancellationToken, ValueTask<ToggleStashResult>>, Task<ToggleStashResult>> _runStashChange;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger _logger;

    /// <summary>起動したことの通知元。</summary>
    private readonly Subject<Unit> _launched = new();

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>検索の候補の一覧。ウィンドウを開いて最初に文字を打ったときに作る。</summary>
    private SearchContext? _context;

    /// <summary>候補を捨てた回数。取得の途中で捨てられた候補を、残したり表示したりしないために使う。</summary>
    private int _contextVersion;

    /// <summary>最後に受け取った検索欄の文字列。</summary>
    private string _latestText = string.Empty;

    /// <summary>今の一覧を作ったときの検索欄の文字列。打った直後で一覧が古いうちは、選んでいる行を操作させない。</summary>
    private string _resultsText = string.Empty;

    /// <summary>一覧を作り直した回数。古いアイコンの取得の結果を捨てるために使う。</summary>
    private int _generation;

    /// <summary>ウィンドウを隠した回数。隠す前に始めた起動や登録の結果を、次に出したウィンドウに反映しないために使う。</summary>
    private int _shownGeneration;

    /// <summary>起動や登録の途中かどうか。続けて押されても1回だけ行う。</summary>
    private bool _isBusy;

    /// <summary>
    /// 初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="searchText">検索欄の文字列。</param>
    /// <param name="runStashChange">Stash を変える処理を、グリッドの操作と同じ順番待ちで行う処理。</param>
    /// <param name="logger">ログの出力先。</param>
    public InstantSearchViewModel(
        IMediator mediator,
        Observable<string> searchText,
        Func<Func<CancellationToken, ValueTask<ToggleStashResult>>, Task<ToggleStashResult>> runStashChange,
        ILogger logger)
    {
        _mediator = mediator;
        _runStashChange = runStashChange;
        _logger = logger;
        _launched.AddTo(ref _disposables);
        SelectedIndex = new BindableReactiveProperty<int>(-1).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);

        var text = searchText.Replay(1).RefCount();
        var isActive = text.Select(value => value.Length > 0);
        IsActive = isActive.ToReadOnlyBindableReactiveProperty().AddTo(ref _disposables);

        MoveSelectionCommand = isActive.ToReactiveCommand<int>().AddTo(ref _disposables);
        MoveSelectionCommand.Subscribe(MoveSelection).AddTo(ref _disposables);

        LaunchSelectedCommand = isActive.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        LaunchSelectedCommand.SubscribeAwait((_, ct) => LaunchAsync(SelectedResult, ct), AwaitOperation.Drop).AddTo(ref _disposables);

        LaunchCommand = new ReactiveCommand<SearchResultViewModel>().AddTo(ref _disposables);
        // 入力を変えた後に残っている前の入力の行は、クリックされても開かない(キーの操作と同じ扱いにする)
        LaunchCommand.SubscribeAwait((result, ct) => LaunchAsync(_resultsText == _latestText ? result : null, ct), AwaitOperation.Drop).AddTo(ref _disposables);

        ToggleStashSelectedCommand = isActive.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        ToggleStashSelectedCommand.SubscribeAwait((_, ct) => ToggleStashAsync(SelectedResult, ct), AwaitOperation.Drop).AddTo(ref _disposables);

        // 打つたびに検索し直す。前の検索が終わっていなければ取り消す
        text.SubscribeAwait(UpdateAsync, AwaitOperation.Switch).AddTo(ref _disposables);

        SelectedIndex.Subscribe(index =>
        {
            foreach (var result in Results)
                result.IsSelected.Value = result.Index == index;
        }).AddTo(ref _disposables);
    }

    /// <summary>検索の結果。点数の高い順。</summary>
    public ObservableCollection<SearchResultViewModel> Results { get; } = [];

    /// <summary>選んでいる行。選んでいなければ -1。</summary>
    public BindableReactiveProperty<int> SelectedIndex { get; }

    /// <summary>一覧の下に出す案内。</summary>
    public BindableReactiveProperty<string> Message { get; }

    /// <summary>検索欄に文字があり、一覧を出しているかどうか。</summary>
    public IReadOnlyBindableReactiveProperty<bool> IsActive { get; }

    /// <summary>起動した。</summary>
    public Observable<Unit> Launched => _launched;

    /// <summary>選ぶ行を動かすコマンド。引数は動かす量。</summary>
    public ReactiveCommand<int> MoveSelectionCommand { get; }

    /// <summary>選んでいる行を起動するコマンド。</summary>
    public ReactiveCommand<Unit> LaunchSelectedCommand { get; }

    /// <summary>指定の行を起動するコマンド(クリック)。</summary>
    public ReactiveCommand<SearchResultViewModel> LaunchCommand { get; }

    /// <summary>選んでいる行を Stash に登録する(登録していれば外す)コマンド。</summary>
    public ReactiveCommand<Unit> ToggleStashSelectedCommand { get; }

    /// <summary>選んでいる行。選んでいないときと、打った直後で一覧がまだ古いときは <see langword="null"/>。</summary>
    private SearchResultViewModel? SelectedResult =>
        _resultsText == _latestText && SelectedIndex.Value >= 0 && SelectedIndex.Value < Results.Count ? Results[SelectedIndex.Value] : null;

    /// <summary>
    /// ウィンドウを隠すときに、一覧と候補を捨てる。次に打ったときに、新しい索引と起動の回数で候補を作り直す。
    /// </summary>
    public void Reset()
    {
        _shownGeneration++;
        InvalidateContext();
        Message.Value = string.Empty;
        Rebuild([], _latestText);
    }

    /// <summary>
    /// 候補を捨て、次に打ったときに作り直させる。取得の途中の候補も使わせない。
    /// </summary>
    private void InvalidateContext()
    {
        _context = null;
        _contextVersion++;
    }

    /// <summary>
    /// 検索欄の文字列に合わせて、一覧を作り直す。
    /// </summary>
    /// <param name="text">検索欄の文字列。</param>
    /// <param name="cancellationToken">中断の通知。次の文字を打つと届く。</param>
    /// <returns>作り直しの完了。</returns>
    private async ValueTask UpdateAsync(string text, CancellationToken cancellationToken)
    {
        Message.Value = string.Empty;
        _latestText = text;
        if (text.Length == 0)
        {
            // 一覧を空にしている間に、グリッドで Stash や起動の回数が変わることがあるので、候補を捨てる
            InvalidateContext();
            Rebuild([], text);
            return;
        }

        try
        {
            IReadOnlyList<SearchResult> results;
            while (true)
            {
                var version = _contextVersion;
                var context = _context;
                if (context is null)
                {
                    // 取り消された後に届いた候補は、ウィンドウを隠した後のものかもしれないので残さない
                    context = await _mediator.QueryAsync(new GetSearchContextQuery(), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (version != _contextVersion)
                        continue; // 取得の途中で Stash が変わった。今の内容で取り直す

                    // データベースを読めなかった候補は、この検索にだけ使い、次の入力で取り直す
                    if (context.IsComplete)
                        _context = context;
                }

                results = await _mediator.QueryAsync(new SearchItemsQuery(context, text, MaxResults), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (version == _contextVersion)
                    break;
            }

            Rebuild(results, text);
            if (results.Count == 0)
                Message.Value = "見つかりませんでした。";
        }
        catch (OperationCanceledException)
        {
            // 次の文字を打った
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "検索できませんでした。");

            // 入力が変わって取り消された古い検索の失敗は、今の案内に出さない
            if (cancellationToken.IsCancellationRequested)
                return;

            // 前の入力の一覧を残すと、Enter で別の対象を開いてしまう
            Rebuild([], text);
            Message.Value = "検索できませんでした。ログを確かめてください。";
        }
    }

    /// <summary>
    /// 一覧を作り直し、最上位を選ぶ。アイコンは待たずにあとから反映する。
    /// </summary>
    /// <param name="results">検索の結果。</param>
    /// <param name="text">一覧を作った検索欄の文字列。</param>
    private void Rebuild(IReadOnlyList<SearchResult> results, string text)
    {
        _resultsText = text;
        var generation = ++_generation;
        foreach (var old in Results)
            old.Dispose();
        Results.Clear();
        for (var i = 0; i < results.Count; i++)
            Results.Add(new SearchResultViewModel(i, results[i]));

        SelectedIndex.Value = Results.Count > 0 ? 0 : -1;
        SelectedIndex.ForceNotify();
        _ = LoadIconsAsync(Results.ToList(), generation);
    }

    /// <summary>
    /// 一覧のアイコンを上から順に取得する。
    /// </summary>
    /// <param name="results">一覧の行。</param>
    /// <param name="generation">作り直した回数。違っていたら途中でやめる。</param>
    /// <returns>取得し終えたら完了するタスク。</returns>
    private async Task LoadIconsAsync(IReadOnlyList<SearchResultViewModel> results, int generation)
    {
        foreach (var result in results)
        {
            if (generation != _generation)
                return;

            try
            {
                ImageSource? icon = await _mediator.QueryAsync(new GetItemIconQuery(result.Entry.ToStashItem()));
                if (generation == _generation)
                    result.Icon.Value = icon;
            }
            catch (Exception ex)
            {
                _logger.LogDebug("検索の結果のアイコンを取得できませんでした。{Type}", ex.GetType().Name);
            }
        }
    }

    /// <summary>
    /// 選ぶ行を動かす。端では止める。
    /// </summary>
    /// <param name="offset">動かす量。</param>
    private void MoveSelection(int offset)
    {
        if (Results.Count == 0)
            return;
        SelectedIndex.Value = Math.Clamp(SelectedIndex.Value + offset, 0, Results.Count - 1);
    }

    /// <summary>
    /// 行を起動する。起動できたら通知し、できなければ案内を出す。
    /// </summary>
    /// <param name="result">起動する行。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask LaunchAsync(SearchResultViewModel? result, CancellationToken cancellationToken)
    {
        if (result is null || _isBusy)
            return;

        _isBusy = true;
        var generation = _shownGeneration;
        try
        {
            SelectedIndex.Value = result.Index;
            var launched = await _mediator.SendAsync(new LaunchItemCommand(result.Entry.ToStashItem()), cancellationToken);

            // 起動を待つ間にウィンドウを隠して出し直していたら、今のウィンドウを隠したり案内を出したりしない
            if (generation != _shownGeneration)
                return;

            if (launched.Succeeded)
            {
                _launched.OnNext(Unit.Default);
                return;
            }

            Message.Value = $"「{result.Name}」を開けません。{launched.Reason}";
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// 行を Stash に登録する。登録していれば外す。
    /// </summary>
    /// <param name="result">対象の行。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask ToggleStashAsync(SearchResultViewModel? result, CancellationToken cancellationToken)
    {
        if (result is null || _isBusy)
            return;

        _isBusy = true;
        var generation = _shownGeneration;
        try
        {
            var (stashed, _) = await _runStashChange(ct => _mediator.SendAsync(new ToggleStashCommand(StashDatabase.DefaultTabId, result.Entry), ct));

            // 登録したかどうかと点数が変わるので、次に打ったときに候補を作り直す
            InvalidateContext();
            if (generation != _shownGeneration)
                return;

            // 待つ間に一覧を作り直していれば、元の行は捨てられている。今の一覧の同じ対象の行に反映する
            foreach (var row in Results.Where(row => row.Entry.Kind == result.Entry.Kind && row.Entry.Target == result.Entry.Target))
                row.IsStashed.Value = stashed;
            Message.Value = stashed
                ? $"「{result.Name}」を Stash に登録しました。もう一度 Ctrl+P で外せます。"
                : $"「{result.Name}」を Stash から外しました。検索欄を空にすると元に戻せます。";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError("Stash を変えられませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);

            // 待つ間にウィンドウを隠して出し直していたら、今のウィンドウの案内を変えない
            if (generation != _shownGeneration)
                return;
            Message.Value = "Stash を変えられませんでした。ログを確かめてください。";
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose()
    {
        _disposables.Dispose();
        foreach (var result in Results)
            result.Dispose();
    }
}
