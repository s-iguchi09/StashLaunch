using R3;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Shell;

/// <summary>
/// ランチャーの窓の ViewModel。
/// </summary>
public sealed class MainWindowViewModel : IDisposable
{
    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 要求の送り先を指定して初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    public MainWindowViewModel(IMediator mediator)
    {
        SearchText = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        HideCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        HideCommand
            .SubscribeAwait(async (_, cancellationToken) => await mediator.SendAsync(new HideLauncherCommand(), cancellationToken))
            .AddTo(ref _disposables);
    }

    /// <summary>検索欄の文字列。</summary>
    public BindableReactiveProperty<string> SearchText { get; }

    /// <summary>窓を隠すコマンド。</summary>
    public ReactiveCommand<Unit> HideCommand { get; }

    /// <summary>
    /// 次に呼び出したときのために、入力の途中だった内容を消す。
    /// </summary>
    public void Reset() => SearchText.Value = string.Empty;

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
