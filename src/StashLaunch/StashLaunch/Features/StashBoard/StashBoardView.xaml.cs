using System.Windows.Controls;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// Stash のグリッド。操作はすべて ViewModel と添付プロパティが受け持つ。
/// </summary>
public partial class StashBoardView : UserControl
{
    /// <summary>
    /// ビューを初期化する。
    /// </summary>
    public StashBoardView() => InitializeComponent();
}
