using System.Windows.Controls;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索の結果の一覧。操作はすべて ViewModel とバインディングが受け持つ。
/// </summary>
public partial class InstantSearchView : UserControl
{
    /// <summary>
    /// ビューを初期化する。
    /// </summary>
    public InstantSearchView() => InitializeComponent();
}
