using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.EasyRegister;

/// <summary>
/// コピーした項目を登録するボタンの ViewModel。ウィンドウを開いている間に、前面に出たとき、登録するとき、グリッドが変わったときだけクリップボードを調べ、常には見張らない。
/// </summary>
public sealed class ClipboardStashViewModel : IDisposable
{
    /// <summary>調べる要求。<see langword="false"/> なら、調べるのをやめてボタンを消す。</summary>
    private readonly Subject<bool> _requests = new();

    /// <summary>登録できるもの。なければ空。</summary>
    private readonly ReactiveProperty<IReadOnlyList<string>> _targets = new([]);

    /// <summary>ウィンドウを開いているかどうか。</summary>
    private bool _isOpen;

    /// <summary>クリップボードを調べるかどうか。</summary>
    private bool _isEnabled = true;

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 要求の送り先と、登録の処理を指定して初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="isSearchEmpty">検索欄が空かどうか。文字があるときは、文字に重ならないようボタンを出さない。</param>
    /// <param name="beginStash">登録先を決め、パスか URL の一覧を登録する処理を返す処理。読んでいる間にタブを変えても、選んだときのタブに登録するため。</param>
    /// <param name="logger">ログの出力先。</param>
    public ClipboardStashViewModel(
        IMediator mediator,
        Observable<bool> isSearchEmpty,
        Func<Action<IReadOnlyList<string>>> beginStash,
        ILogger<ClipboardStashViewModel> logger)
    {
        _requests.AddTo(ref _disposables);
        _targets.AddTo(ref _disposables);

        // 調べている間にウィンドウを隠したり出し直したりしたら、前の結果は使わない
        _requests.SubscribeAwait(
            async (detects, cancellationToken) =>
            {
                // 前面に戻ったときに調べ直す間は、押そうとしているボタンを消さない。登録するときに読み直すので、古いものは登録しない
                var targets = detects ? await QueryAsync(new DetectClipboardQuery(), cancellationToken) : [];
                if (!cancellationToken.IsCancellationRequested)
                    _targets.Value = targets;
            },
            AwaitOperation.Switch).AddTo(ref _disposables);

        IsVisible = _targets.CombineLatest(isSearchEmpty, (targets, empty) => empty && targets.Count > 0)
            .ToReadOnlyBindableReactiveProperty().AddTo(ref _disposables);
        Description = _targets.Select(Describe).ToReadOnlyBindableReactiveProperty(string.Empty).AddTo(ref _disposables);

        StashCommand = IsVisible.AsObservable().ToReactiveCommand<Unit>(false).AddTo(ref _disposables);

        // 応答の遅い場所のものを登録している間に、別のものを登録することがあるので、前の登録の終わりを待たずに始める
        StashCommand.SubscribeAwait(
            async (_, cancellationToken) =>
            {
                var stash = beginStash();
                _requests.OnNext(false);

                // 調べた後に別のものをコピーしていることがあるので、読み直して、今コピーされているものを登録する
                var stashed = await QueryAsync(new DetectClipboardQuery(ForStash: true), cancellationToken);
                stash(stashed);

                // 読んでいる間にウィンドウを開き直していたら、登録したものだけを除き、後からコピーしたもののボタンは残す
                _targets.Value = _targets.Value.Except(stashed).ToList();
            },
            AwaitOperation.Parallel).AddTo(ref _disposables);

        // コピーした項目を調べる。失敗したら記録して、空とみなす
        async ValueTask<IReadOnlyList<string>> QueryAsync(DetectClipboardQuery query, CancellationToken cancellationToken)
        {
            try
            {
                return await mediator.QueryAsync(query, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("コピーした項目を調べられませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
                return [];
            }
        }
    }

    /// <summary>
    /// クリップボードを調べるかどうか。設定で変わる。UI スレッドで変える。
    /// ウィンドウを開いている間に変わったら、すぐに合わせる。止めたら、出しているボタンも消し、調べている途中の結果も使わない。
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
                return;
            _isEnabled = value;
            Refresh();
        }
    }

    /// <summary>ボタンを出すかどうか。</summary>
    public IReadOnlyBindableReactiveProperty<bool> IsVisible { get; }

    /// <summary>ボタンの説明。登録するものを書く。</summary>
    public IReadOnlyBindableReactiveProperty<string> Description { get; }

    /// <summary>コピーした項目を登録するコマンド(<c>Ctrl+Shift+V</c>)。</summary>
    public ReactiveCommand<Unit> StashCommand { get; }

    /// <summary>
    /// ウィンドウが前面に出たときに、クリップボードを調べ始める。結果を待たない。UI スレッドで呼ぶ。
    /// </summary>
    public void Detect()
    {
        _isOpen = true;
        _requests.OnNext(IsEnabled);
    }

    /// <summary>
    /// グリッドの項目や設定が変わったときに、調べ直す。ウィンドウを隠しているときは調べない。UI スレッドで呼ぶ。
    /// </summary>
    public void Refresh()
    {
        if (_isOpen)
            _requests.OnNext(IsEnabled);
    }

    /// <summary>
    /// ウィンドウを隠すときに、ボタンを消す。
    /// </summary>
    public void Reset()
    {
        _isOpen = false;
        _requests.OnNext(false);
    }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();

    /// <summary>
    /// 登録するものの説明を作る。
    /// </summary>
    /// <param name="targets">パスか URL の一覧。</param>
    /// <returns>説明。</returns>
    private static string Describe(IReadOnlyList<string> targets) => targets.Count switch
    {
        0 => string.Empty,
        1 => $"{targets[0]} を Stash に登録 (Ctrl+Shift+V)",
        _ => $"{targets[0]} ほか{targets.Count - 1}件を Stash に登録 (Ctrl+Shift+V)",
    };
}
