using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓を作って開く。窓は 1 つだけにし、閉じたら ViewModel を破棄する。
/// </summary>
/// <param name="services">ViewModel を作るためのサービス。</param>
public sealed class SettingsWindowService(IServiceProvider services) : ISettingsWindow
{
    /// <summary>開いている窓。開いていなければ <see langword="null"/>。</summary>
    private SettingsWindow? _window;

    /// <summary>
    /// 窓を開く。開いていれば元の大きさに戻して前に出す。
    /// </summary>
    public void Show()
    {
        if (_window is { } opened)
        {
            if (opened.WindowState == WindowState.Minimized)
                opened.WindowState = WindowState.Normal;
            opened.Activate();
            return;
        }

        var viewModel = services.GetRequiredService<SettingsViewModel>();
        var window = new SettingsWindow { DataContext = viewModel };
        window.Closed += (_, _) =>
        {
            viewModel.Dispose();
            _window = null;
        };
        _window = window;
        window.Show();
        window.Activate();
    }
}
