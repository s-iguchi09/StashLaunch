using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using System.Windows.Media;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索の結果の一覧の 1 行。
/// </summary>
public sealed class SearchResultViewModel : IDisposable
{
    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 1 行を初期化する。
    /// </summary>
    /// <param name="index">行の位置(0 から)。</param>
    /// <param name="result">検索の結果。</param>
    public SearchResultViewModel(int index, SearchResult result)
    {
        Index = index;
        Entry = result.Entry;
        Icon = new BindableReactiveProperty<ImageSource?>().AddTo(ref _disposables);
        IsSelected = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        IsStashed = new BindableReactiveProperty<bool>(result.IsStashed).AddTo(ref _disposables);
    }

    /// <summary>行の位置(0 から)。</summary>
    public int Index { get; }

    /// <summary>索引の 1 件。</summary>
    public IndexEntry Entry { get; }

    /// <summary>表示する名前。</summary>
    public string Name => Entry.Name;

    /// <summary>名前の下に添える説明。</summary>
    public string Detail => Entry.Detail;

    /// <summary>アイコンが取れないときに出す文字(Segoe Fluent Icons)。</summary>
    public string FallbackGlyph => Entry.Kind switch
    {
        StashItemKind.Folder => "\uE8B7",
        StashItemKind.Url => "\uE774",
        StashItemKind.App => "\uE71D",
        _ => "\uE7C3",
    };

    /// <summary>アイコン。取得するまでは <see langword="null"/>。</summary>
    public BindableReactiveProperty<ImageSource?> Icon { get; }

    /// <summary>選んでいるかどうか。</summary>
    public BindableReactiveProperty<bool> IsSelected { get; }

    /// <summary>Stash に登録しているかどうか。</summary>
    public BindableReactiveProperty<bool> IsStashed { get; }

    /// <summary>
    /// プロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
