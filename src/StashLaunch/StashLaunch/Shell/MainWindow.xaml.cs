using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// ランチャーのウィンドウ。
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// ウィンドウを初期化し、ViewModel を DataContext に設定する。
    /// </summary>
    /// <param name="viewModel">ウィンドウの ViewModel。</param>
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
