using R3;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブの種類。
/// </summary>
public enum TabKind
{
    /// <summary>利用者が作り、項目を手で並べるタブ。</summary>
    Manual,

    /// <summary>起動した回数の多い順に並ぶ「よく使う」タブ。</summary>
    Frequent,

    /// <summary>最後に起動した順に並ぶ「履歴」タブ。</summary>
    Recent,

    /// <summary>種類ごとに並ぶ「カテゴリ」タブ。</summary>
    Category,
}

/// <summary>
/// タブの見出し 1 つの ViewModel。
/// </summary>
public sealed class TabViewModel : IDisposable
{
    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// タブの見出しを初期化する。
    /// </summary>
    /// <param name="kind">種類。</param>
    /// <param name="id">利用者のタブの ID。自動のタブなら 0。</param>
    /// <param name="name">名前。</param>
    /// <param name="sendHere">マスの項目をこのタブへ送る処理(右クリックのメニュー)。</param>
    public TabViewModel(TabKind kind, long id, string name, Action<TabViewModel, StashTileViewModel> sendHere)
    {
        Kind = kind;
        Id = id;
        Name = new BindableReactiveProperty<string>(name).AddTo(ref _disposables);
        EditingName = new BindableReactiveProperty<string>(name).AddTo(ref _disposables);
        IsSelected = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsEditing = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsDropTarget = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        SendHereCommand = new ReactiveCommand<StashTileViewModel>().AddTo(ref _disposables);
        SendHereCommand.Subscribe(tile => sendHere(this, tile)).AddTo(ref _disposables);
    }

    /// <summary>種類。</summary>
    public TabKind Kind { get; }

    /// <summary>利用者のタブの ID。自動のタブなら 0。</summary>
    public long Id { get; }

    /// <summary>利用者が作ったタブかどうか。項目を登録、移動、外せるのはこのタブだけ。</summary>
    public bool IsManual => Kind == TabKind.Manual;

    /// <summary>消せるかどうか。最初からある「Stash」タブと、自動のタブは消せない。</summary>
    public bool CanDelete => IsManual && Id != StashDatabase.DefaultTabId;

    /// <summary>名前の前に出す文字(Segoe Fluent Icons)。無ければ空。</summary>
    public string Glyph => Kind switch
    {
        TabKind.Frequent => "\uE945",
        TabKind.Recent => "\uE81C",
        TabKind.Category => "\uE8A9",
        _ => Id == StashDatabase.DefaultTabId ? "\uE718" : string.Empty,
    };

    /// <summary>名前。</summary>
    public BindableReactiveProperty<string> Name { get; }

    /// <summary>名前を変えている途中の文字列。</summary>
    public BindableReactiveProperty<string> EditingName { get; }

    /// <summary>今開いているタブかどうか。</summary>
    public BindableReactiveProperty<bool> IsSelected { get; }

    /// <summary>名前を変えている途中かどうか。</summary>
    public BindableReactiveProperty<bool> IsEditing { get; }

    /// <summary>ドラッグ中に、ここへ落とすと送られるかどうか。</summary>
    public BindableReactiveProperty<bool> IsDropTarget { get; }

    /// <summary>マスの項目を、このタブへ送るコマンド(右クリックのメニュー)。引数はマス。</summary>
    public ReactiveCommand<StashTileViewModel> SendHereCommand { get; }

    /// <summary>
    /// プロパティとコマンドを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
