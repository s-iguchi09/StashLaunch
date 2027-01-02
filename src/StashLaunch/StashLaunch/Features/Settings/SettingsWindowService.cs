using Microsoft.Extensions.DependencyInjection;
using StashLaunch.Shell;
using System.Windows;
using System.Windows.Threading;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面を作って開く。ウィンドウは1つだけにし、閉じたら ViewModel を破棄する。
/// </summary>
/// <param name="services">ViewModel を作るためのサービス。</param>
/// <param name="tray">閉じた後に保存できなかったことを知らせる、トレイのアイコン。</param>
public sealed class SettingsWindowService(IServiceProvider services, TrayIconService tray) : ISettingsWindow
{
    /// <summary>開いているウィンドウ。開いていなければ <see langword="null"/>。</summary>
    private SettingsWindow? _window;

    /// <summary>
    /// ウィンドウを開く。開いていれば元の大きさに戻して前に出す。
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

        // DI のコンテナーに破棄を任せると、閉じた後もコンテナーが持ち続けるので、コンテナーの外で作って閉じたときに破棄する
        var viewModel = ActivatorUtilities.CreateInstance<SettingsViewModel>(services);
        var window = new SettingsWindow { DataContext = viewModel };
        window.Closed += async (_, _) =>
        {
            _window = null;

            // 入力の途中で閉じても、打ち終えたホットキーを保存してから破棄する。保存で例外が出ても破棄する。
            // ウィンドウはもうないので、保存できなかったことはトレイのお知らせで伝える
            try
            {
                if (!await viewModel.FlushAsync())
                    tray.ShowWarning("設定を保存できませんでした", SettingsViewModel.SaveFailedMessage);
            }
            finally
            {
                viewModel.Dispose();
            }
        };
        _window = window;
        window.Show();
        window.Activate();

        // 出した直後の1枚目が描かれず、大きさを変えるまで白いままになることがあった(原因は未確認)。
        // 描き終えた後に大きさを一度変えて、描き直させる
        window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            window.Height += 1;
            window.Height -= 1;
        });
    }
}
