using System.Windows;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓。処理は <see cref="SettingsViewModel"/> に置く。
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>
    /// 画面を組み立てる。
    /// </summary>
    public SettingsWindow() => InitializeComponent();
}
