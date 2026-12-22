using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.StashBoard;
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
    /// <param name="boardLogger">Stash のグリッドのログの出力先。省略するとログを出さない。</param>
    public MainWindowViewModel(IMediator mediator, ILogger<StashBoardViewModel>? boardLogger = null)
    {
        SearchText = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        HideCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        HideCommand
            .SubscribeAwait(async (_, cancellationToken) => await mediator.SendAsync(new HideLauncherCommand(), cancellationToken))
            .AddTo(ref _disposables);

        // 検索欄に文字があるときは、矢印キーなどを検索欄に譲る
        Board = new StashBoardViewModel(
            mediator,
            SearchText.Select(string.IsNullOrEmpty),
            boardLogger ?? NullLogger<StashBoardViewModel>.Instance).AddTo(ref _disposables);

        // 起動したら窓を隠す
        Board.Launched
            .SubscribeAwait(async (_, cancellationToken) => await mediator.SendAsync(new HideLauncherCommand(), cancellationToken))
            .AddTo(ref _disposables);
    }

    /// <summary>検索欄の文字列。</summary>
    public BindableReactiveProperty<string> SearchText { get; }

    /// <summary>窓を隠すコマンド。</summary>
    public ReactiveCommand<Unit> HideCommand { get; }

    /// <summary>Stash のグリッド。</summary>
    public StashBoardViewModel Board { get; }

    /// <summary>
    /// 次に呼び出したときのために、入力の途中だった内容と選択を消す。
    /// </summary>
    public void Reset()
    {
        SearchText.Value = string.Empty;
        Board.Reset();
    }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
