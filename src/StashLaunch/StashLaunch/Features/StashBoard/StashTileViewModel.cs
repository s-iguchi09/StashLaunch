using R3;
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
    public StashTileViewModel(int index, StashItem? item)
    {
        Index = index;
        Item = item;
        Icon = new BindableReactiveProperty<ImageSource?>().AddTo(ref _disposables);
        IsMissing = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsSelected = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsDropTarget = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        ToolTip = IsMissing
            .Select(isMissing => item is null ? null : isMissing ? $"見つかりません: {item.Target}" : item.Target)
            .ToReadOnlyBindableReactiveProperty()
            .AddTo(ref _disposables);
    }

    /// <summary>マスの位置(0 から)。</summary>
    public int Index { get; }

    /// <summary>置いている項目。空きのマスなら <see langword="null"/>。</summary>
    public StashItem? Item { get; }

    /// <summary>空きのマスかどうか。</summary>
    public bool IsEmpty => Item is null;

    /// <summary>表示する名前。</summary>
    public string Name => Item?.DisplayName ?? string.Empty;

    /// <summary>ツールチップに出す対象のパスか URL。</summary>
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
