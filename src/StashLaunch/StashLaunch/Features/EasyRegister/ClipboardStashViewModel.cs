using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.EasyRegister;

/// <summary>
/// コピーした項目を Stash するボタンの ViewModel。窓を出したときだけクリップボードを調べ、常には見張らない。
/// </summary>
public sealed class ClipboardStashViewModel : IDisposable
{
    /// <summary>調べる要求。<see langword="false"/> なら、調べるのをやめてボタンを消す。</summary>
    private readonly Subject<bool> _requests = new();

    /// <summary>登録できるもの。無ければ空。</summary>
    private readonly ReactiveProperty<IReadOnlyList<string>> _targets = new([]);

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 要求の送り先と、登録の処理を指定して初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="isSearchEmpty">検索欄が空かどうか。文字があるときは、文字に重ならないようボタンを出さない。</param>
    /// <param name="stash">パスか URL の一覧を登録する処理。</param>
    /// <param name="logger">ログの出力先。</param>
    public ClipboardStashViewModel(
        IMediator mediator,
        Observable<bool> isSearchEmpty,
        Action<IReadOnlyList<string>> stash,
        ILogger<ClipboardStashViewModel> logger)
    {
        _requests.AddTo(ref _disposables);
        _targets.AddTo(ref _disposables);

        // 調べている間に窓を隠したり出し直したりしたら、前の結果は使わない
        _requests.SubscribeAwait(
            async (detects, cancellationToken) =>
            {
                _targets.Value = [];
                if (!detects)
                    return;

                try
                {
                    var targets = await mediator.QueryAsync(new DetectClipboardQuery(), cancellationToken);
                    if (!cancellationToken.IsCancellationRequested)
                        _targets.Value = targets;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError("コピーした項目を調べられませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
                }
            },
            AwaitOperation.Switch).AddTo(ref _disposables);

        IsVisible = _targets.CombineLatest(isSearchEmpty, (targets, empty) => empty && targets.Count > 0)
            .ToReadOnlyBindableReactiveProperty().AddTo(ref _disposables);
        Description = _targets.Select(Describe).ToReadOnlyBindableReactiveProperty(string.Empty).AddTo(ref _disposables);

        StashCommand = IsVisible.AsObservable().ToReactiveCommand<Unit>(false).AddTo(ref _disposables);
        StashCommand.Subscribe(_ =>
        {
            var targets = _targets.Value;
            _requests.OnNext(false);
            stash(targets);
        }).AddTo(ref _disposables);
    }

    /// <summary>クリップボードを調べるかどうか。設定で変わる。</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>ボタンを出すかどうか。</summary>
    public IReadOnlyBindableReactiveProperty<bool> IsVisible { get; }

    /// <summary>ボタンの説明。登録するものを書く。</summary>
    public IReadOnlyBindableReactiveProperty<string> Description { get; }

    /// <summary>コピーした項目を登録するコマンド(<c>Ctrl + Shift + V</c>)。</summary>
    public ReactiveCommand<Unit> StashCommand { get; }

    /// <summary>
    /// 窓を出したときに、クリップボードを調べ始める。結果を待たない。UI スレッドで呼ぶ。
    /// </summary>
    public void Detect() => _requests.OnNext(IsEnabled);

    /// <summary>
    /// 窓を隠すときに、ボタンを消す。
    /// </summary>
    public void Reset() => _requests.OnNext(false);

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
        1 => $"{targets[0]} を Stash に追加 (Ctrl+Shift+V)",
        _ => $"{targets[0]} ほか {targets.Count - 1} 件を Stash に追加 (Ctrl+Shift+V)",
    };
}
