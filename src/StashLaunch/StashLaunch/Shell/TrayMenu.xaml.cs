using System.Windows.Controls;

namespace StashLaunch.Shell;

/// <summary>
/// トレイのアイコンのメニュー。
/// </summary>
public partial class TrayMenu : ContextMenu
{
    /// <summary>
    /// XAML を読み込んで初期化する。
    /// </summary>
    public TrayMenu() => InitializeComponent();
}
