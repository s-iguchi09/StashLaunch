using System.Windows;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面。処理は <see cref="SettingsViewModel"/> に置く。
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>
    /// ウィンドウを組み立てる。
    /// </summary>
    public SettingsWindow() => InitializeComponent();
}
