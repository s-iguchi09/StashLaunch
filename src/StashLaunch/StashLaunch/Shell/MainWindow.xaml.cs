using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// ランチャーの窓。
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// 窓を初期化し、ViewModel を DataContext に設定する。
    /// </summary>
    /// <param name="viewModel">窓の ViewModel。</param>
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
