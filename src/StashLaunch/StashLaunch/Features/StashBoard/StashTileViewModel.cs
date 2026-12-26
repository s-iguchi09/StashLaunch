using R3;
using StashLaunch.Features.FolderExpansion;
using System.Windows.Media;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// グリッドの 1 マス。項目のあるマスと、空きのマスがある。
/// </summary>
public sealed class StashTileViewModel : IDisposable
{
    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// マスを初期化する。
    /// </summary>
    /// <param name="index">マスの位置(0 から)。</param>
    /// <param name="item">置いている項目。空きのマスなら <see langword="null"/>。</param>
    /// <param name="isPinned">自動のタブで、利用者のタブに登録している項目かどうか(📌 の印を出す)。</param>
    /// <param name="isDropSlot">利用者のタブの空きのマスかどうか(落とす先として枠を出す)。</param>
    public StashTileViewModel(int index, StashItem? item, bool isPinned = false, bool isDropSlot = true)
    {
        Index = index;
        Item = item;
        IsPinned = isPinned;
        IsDropSlot = item is null && isDropSlot;
        IsExpanded = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        Expansion = new BindableReactiveProperty<FolderExpansionViewModel?>().AddTo(ref _disposables);
        Icon = new BindableReactiveProperty<ImageSource?>().AddTo(ref _disposables);
        IsMissing = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsSelected = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsDropTarget = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsEditingMemo = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        EditingMemo = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        KeepsMemoSelection = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        ShortcutKey = new BindableReactiveProperty<TileKey?>().AddTo(ref _disposables);
        ToolTip = IsMissing
            .CombineLatest(ShortcutKey, (isMissing, key) => item is null
                ? null
                : (isMissing ? $"見つかりません: {item.Target}" : item.Target) + (key is null ? string.Empty : $"\nAlt + {key.Label} で開く"))
            .ToReadOnlyBindableReactiveProperty()
            .AddTo(ref _disposables);
    }

    /// <summary>マスの位置(0 から)。</summary>
    public int Index { get; }

    /// <summary>置いている項目。空きのマスなら <see langword="null"/>。</summary>
    public StashItem? Item { get; }

    /// <summary>空きのマスかどうか。</summary>
    public bool IsEmpty => Item is null;

    /// <summary>自動のタブで、利用者のタブに登録している項目かどうか(📌 の印を出す)。</summary>
    public bool IsPinned { get; }

    /// <summary>利用者のタブの空きのマスかどうか(落とす先として枠を出す)。</summary>
    public bool IsDropSlot { get; }

    /// <summary>中身を展開できるフォルダかどうか。</summary>
    public bool CanExpand => Item?.Kind == StashItemKind.Folder;

    /// <summary>フォルダの中身を展開しているかどうか。</summary>
    public BindableReactiveProperty<bool> IsExpanded { get; }

    /// <summary>展開している中身。展開していなければ <see langword="null"/>。</summary>
    public BindableReactiveProperty<FolderExpansionViewModel?> Expansion { get; }

    /// <summary>表示する名前。</summary>
    public string Name => Item?.DisplayName ?? string.Empty;

    /// <summary>縦型のリストで、名前の下に出す文字。メモがあればメモ、無ければ対象のパスか URL。</summary>
    public string Detail => Item is null ? string.Empty : Item.Memo.Length > 0 ? Item.Memo : Item.Target;

    /// <summary>メモを書き換えている途中かどうか。</summary>
    public BindableReactiveProperty<bool> IsEditingMemo { get; }

    /// <summary>書き換えている途中のメモ。</summary>
    public BindableReactiveProperty<string> EditingMemo { get; }

    /// <summary>
    /// メモの編集を続きから始めるかどうか。マスを作り直したときに、書いている途中の文を全体選択して、次の入力で消さないようにする。
    /// </summary>
    public BindableReactiveProperty<bool> KeepsMemoSelection { get; }

    /// <summary><c>Alt</c> と一緒に押すと起動するキー。空きのマスや、割り当てるキーが無いマスでは <see langword="null"/>。</summary>
    public BindableReactiveProperty<TileKey?> ShortcutKey { get; }

    /// <summary>ツールチップに出す、対象のパスか URL と、起動するキー。</summary>
    public IReadOnlyBindableReactiveProperty<string?> ToolTip { get; }

    /// <summary>アイコンが取れないときに出す文字(Segoe Fluent Icons)。</summary>
    public string FallbackGlyph => Item?.Kind switch
    {
        StashItemKind.Folder => "\uE8B7",
        StashItemKind.Url => "\uE774",
        StashItemKind.App => "\uE71D",
        _ => "\uE7C3",
    };

    /// <summary>アイコン。取得するまでは <see langword="null"/>。</summary>
    public BindableReactiveProperty<ImageSource?> Icon { get; }

    /// <summary>対象が見つからない(リンク切れ)かどうか。</summary>
    public BindableReactiveProperty<bool> IsMissing { get; }

    /// <summary>キーボードで選んでいるかどうか。</summary>
    public BindableReactiveProperty<bool> IsSelected { get; }

    /// <summary>ドラッグ中に、ここへ落とすと置かれるマスかどうか。</summary>
    public BindableReactiveProperty<bool> IsDropTarget { get; }

    /// <summary>
    /// プロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
