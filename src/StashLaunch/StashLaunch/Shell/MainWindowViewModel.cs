using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.EasyRegister;
using StashLaunch.Features.InstantSearch;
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
    /// <param name="searchLogger">検索の一覧のログの出力先。省略するとログを出さない。</param>
    /// <param name="clipboardLogger">コピーした項目を調べる処理のログの出力先。省略するとログを出さない。</param>
    public MainWindowViewModel(
        IMediator mediator,
        ILogger<StashBoardViewModel>? boardLogger = null,
        ILogger<InstantSearchViewModel>? searchLogger = null,
        ILogger<ClipboardStashViewModel>? clipboardLogger = null)
    {
        SearchText = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        AutoHide = new BindableReactiveProperty<bool>(true).AddTo(ref _disposables);
        IsPinned = new BindableReactiveProperty<bool>(false).AddTo(ref _disposables);

        // 📌のボタンは検索欄からフォーカスを奪わないよう Tab で移れないので、キーでも切り替えられるようにする
        TogglePinCommand = AutoHide.ToReactiveCommand<Unit>().AddTo(ref _disposables);
        TogglePinCommand.Subscribe(_ => IsPinned.Value = !IsPinned.Value).AddTo(ref _disposables);
        HideCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        HideCommand
            .SubscribeAwait(async (_, cancellationToken) => await mediator.SendAsync(new HideLauncherCommand(), cancellationToken))
            .AddTo(ref _disposables);

        // 設定の窓を開くと、ランチャーの窓はフォーカスを失って隠れる
        OpenSettingsCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        OpenSettingsCommand
            .SubscribeAwait(async (_, cancellationToken) => await mediator.SendAsync(new Features.Settings.OpenSettingsCommand(), cancellationToken))
            .AddTo(ref _disposables);

        // 検索欄に文字があるときは、矢印キーなどを検索欄に譲る
        Board = new StashBoardViewModel(
            mediator,
            SearchText.Select(string.IsNullOrEmpty),
            boardLogger ?? NullLogger<StashBoardViewModel>.Instance).AddTo(ref _disposables);

        // 検索を始めたら、グリッドは結果の一覧に替わるので、展開したフォルダの中身を残さない
        SearchText.Where(text => text.Length > 0).Subscribe(_ => Board.CollapseExpansion()).AddTo(ref _disposables);

        Clipboard = new ClipboardStashViewModel(
            mediator,
            SearchText.Select(string.IsNullOrEmpty),
            Board.BeginStashToCurrentTab,
            clipboardLogger ?? NullLogger<ClipboardStashViewModel>.Instance).AddTo(ref _disposables);

        // 検索やドラッグなど、ボタンのほかの方法で登録したり外したりしたときも、ボタンを出すかどうかを合わせる
        Board.Settled.Subscribe(_ => Clipboard.Refresh()).AddTo(ref _disposables);

        // Esc は、フォルダの中身を展開していれば閉じ、検索欄に文字があれば消してグリッドに戻り、どちらも無ければ窓を隠す
        EscapeCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        EscapeCommand
            .SubscribeAwait(async (_, cancellationToken) =>
            {
                if (Board.CollapseExpansion())
                    return;
                if (SearchText.Value.Length > 0)
                    SearchText.Value = string.Empty;
                else
                    await mediator.SendAsync(new HideLauncherCommand(), cancellationToken);
            })
            .AddTo(ref _disposables);

        // 検索で Stash を変えるときは、グリッドの操作と同じ順番待ちに乗せ、終わったらグリッドを読み直す。
        // 外したときは、メモごと元に戻せるよう、グリッドで外したときと同じ履歴に載せる
        Search = new InstantSearchViewModel(
            mediator,
            SearchText,
            change => Board.EnqueueExternalChangeAsync(change, _ => true, toggled => toggled.Removed),
            searchLogger ?? NullLogger<InstantSearchViewModel>.Instance).AddTo(ref _disposables);

        // 検索から起動したら、起動の記録が変わるので、自動のタブを読み直す
        Search.Launched.Subscribe(_ => Board.RefreshAutoTab()).AddTo(ref _disposables);

        // 起動したら窓を隠す
        Board.Launched.Merge(Search.Launched)
            .SubscribeAwait(async (_, cancellationToken) => await mediator.SendAsync(new HideLauncherCommand(), cancellationToken))
            .AddTo(ref _disposables);
    }

    /// <summary>Esc のコマンド。展開した中身があれば閉じ、検索欄に文字があれば消し、無ければ窓を隠す。</summary>
    public ReactiveCommand<Unit> EscapeCommand { get; }

    /// <summary>検索の結果の一覧。</summary>
    public InstantSearchViewModel Search { get; }

    /// <summary>コピーした項目を Stash するボタン。</summary>
    public ClipboardStashViewModel Clipboard { get; }

    /// <summary>検索欄の文字列。</summary>
    public BindableReactiveProperty<string> SearchText { get; }

    /// <summary>窓を隠すコマンド。</summary>
    public ReactiveCommand<Unit> HideCommand { get; }

    /// <summary>設定の窓を開くコマンド(歯車のボタン、<c>Ctrl + ,</c>)。</summary>
    public ReactiveCommand<Unit> OpenSettingsCommand { get; }

    /// <summary>Stash のグリッド。</summary>
    public StashBoardViewModel Board { get; }

    /// <summary>フォーカスが外れたら窓を隠すかどうか。設定で変わる。</summary>
    public BindableReactiveProperty<bool> AutoHide { get; }

    /// <summary>📌のロックを切り替えるコマンド(<c>Ctrl + Shift + P</c>)。<c>Ctrl + P</c> は検索の結果を Stash するのに使う。自動で隠す設定のときだけ使える。</summary>
    public ReactiveCommand<Unit> TogglePinCommand { get; }

    /// <summary>📌のロック。ロック中は、フォーカスが外れても隠さない。窓を隠すと外れる。</summary>
    public BindableReactiveProperty<bool> IsPinned { get; }

    /// <summary>フォーカスが外れたときに、窓を隠すかどうか。</summary>
    public bool HidesOnDeactivate => AutoHide.Value && !IsPinned.Value;

    /// <summary>
    /// 次に呼び出したときのために、入力の途中だった内容と選択を消す。
    /// </summary>
    public void Reset()
    {
        // グリッドを戻す操作で、クリップボードを調べ直さないよう、先に止める
        Clipboard.Reset();
        SearchText.Value = string.Empty;
        IsPinned.Value = false;
        Board.Reset();
        Search.Reset();
    }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
