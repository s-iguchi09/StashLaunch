using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Interop;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace StashLaunch.Shell;

/// <summary>
/// <see cref="MainWindow"/> の出し入れ、位置、見た目を受け持つ。
/// 呼び出しを速くするため、隠している間も窓は表示したままにし、DWM の cloak で見えなくしておく。
/// </summary>
/// <param name="window">ランチャーの窓。</param>
/// <param name="viewModel">窓の ViewModel。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class LauncherWindowService(
    MainWindow window,
    MainWindowViewModel viewModel,
    ILogger<LauncherWindowService> logger) : ILauncherWindow
{
    /// <summary>仮想デスクトップの状態。</summary>
    private readonly VirtualDesktop _virtualDesktop = new();

    /// <summary>窓の大きさ(拡大率100%のとき)。</summary>
    private Size _size;

    /// <summary>窓のハンドル。</summary>
    private nint _handle;

    /// <inheritdoc/>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// 窓を作り、見えない状態で一度描画しておく。アプリの起動時に1回だけ呼ぶ。
    /// </summary>
    public void Prepare()
    {
        _size = new(window.Width, window.Height);
        _handle = new WindowInteropHelper(window).EnsureHandle();

        // ShowInTaskbar="False" にすると WPF が隠れた親の窓を付け、仮想デスクトップ間で移せなくなる。
        // 親を持たない窓のまま、タスクバーと Alt+Tab から外す
        var style = User32.GetWindowLongPtrW(_handle, User32.GWL_EXSTYLE);
        User32.SetWindowLongPtrW(_handle, User32.GWL_EXSTYLE, (nint)((long)style | User32.WS_EX_TOOLWINDOW));

        var source = HwndSource.FromHwnd(_handle)!;
        source.CompositionTarget!.BackgroundColor = Colors.Transparent;
        source.AddHook(OnMessage);
        Dwmapi.SetRoundCorner(_handle);
        Dwmapi.SetAcrylic(_handle);

        window.Deactivated += (_, _) => Close();
        window.ShowActivated = false;
        Dwmapi.SetCloak(_handle, true);
        window.Show();
    }

    /// <inheritdoc/>
    public void Open()
    {
        var started = Stopwatch.GetTimestamp();
        if (IsOpen)
        {
            Activate();
            return;
        }

        IsOpen = true;

        // 表示したままの窓は、最後に隠したときの仮想デスクトップに残る。
        // そのまま前面に出すとデスクトップごと切り替わるため、いま前面にある窓のデスクトップへ移す。
        // 前面の窓がどのデスクトップにも属さない(空のデスクトップでタスクバーが前面など)ときは、
        // 表示し直して Windows に今のデスクトップへ置かせる
        if (!_virtualDesktop.IsOnCurrentDesktop(_handle))
        {
            var isMoved = _virtualDesktop.MoveToDesktopOf(_handle, User32.GetForegroundWindow());
            if (!isMoved)
                ShowAgain();
            logger.LogInformation("窓を今の仮想デスクトップへ移しました。方法: {Method}", isMoved ? "移動" : "表示し直し");
        }

        var isDpiChanged = MoveToCursorMonitor();

        // テーマが変わると WPF が背景を設定し直すため、毎回 Acrylic に戻す
        Dwmapi.SetAcrylic(_handle);

        // 呼び出し直後の入力を受け取れるよう、見せるより先にフォーカスを移す
        Activate();

        if (isDpiChanged)
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Reveal); // 新しい DPI で描き直してから見せる
        else
            Reveal();

        logger.LogDebug("表示の処理 開始={Started} 所要={Elapsed:F1}ms", started, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <inheritdoc/>
    public void Close()
    {
        if (!IsOpen)
            return;

        IsOpen = false;
        Dwmapi.SetCloak(_handle, true);
        viewModel.Reset();
        ShowAgain();
    }

    /// <summary>
    /// 窓を見えるようにする。待っている間に隠されていたら何もしない。
    /// </summary>
    private void Reveal()
    {
        if (IsOpen)
            Dwmapi.SetCloak(_handle, false);
    }

    /// <summary>
    /// 見えない状態のまま、いったん非表示にしてから表示し直す。
    /// 非表示にすると、フォーカスが直前に使っていた窓へ戻る。
    /// </summary>
    private void ShowAgain()
    {
        window.Hide();
        window.Show();
    }

    /// <summary>
    /// 窓を前面に出し、検索欄へフォーカスを移す。
    /// </summary>
    private void Activate()
    {
        User32.SetForegroundWindow(_handle);
        Keyboard.Focus(window.SearchBox);
        if (User32.GetForegroundWindow() != _handle)
            logger.LogWarning("窓を前面に出せませんでした。");
    }

    /// <summary>
    /// カーソルのある画面の中央へ移す。
    /// </summary>
    /// <returns>移したことで窓の DPI が変わったら <see langword="true"/>。</returns>
    private bool MoveToCursorMonitor()
    {
        User32.GetCursorPos(out var cursor);
        var monitor = User32.MonitorFromPoint(cursor, User32.MONITOR_DEFAULTTONEAREST);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!User32.GetMonitorInfoW(monitor, ref info)
            || User32.GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0)
        {
            logger.LogWarning("画面の情報を取得できないため、前回の位置に表示します。");
            return false;
        }

        var area = info.WorkArea;
        var bounds = WindowPlacement.CenterIn(
            new(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top), _size, dpi);

        var previousDpi = User32.GetDpiForWindow(_handle);
        SetBounds(bounds);
        if (User32.GetDpiForWindow(_handle) == previousDpi)
            return false;

        // DPI の違う画面へ移ると WPF が大きさを変えるため、計算した範囲に合わせ直す
        SetBounds(bounds);
        return true;
    }

    /// <summary>
    /// 窓の位置と大きさを設定する。
    /// </summary>
    /// <param name="bounds">窓の範囲(物理ピクセル)。</param>
    private void SetBounds(Int32Rect bounds) =>
        User32.SetWindowPos(_handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, User32.SWP_NOZORDER | User32.SWP_NOACTIVATE);

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="hwnd">窓のハンドル。</param>
    /// <param name="message">メッセージの番号。</param>
    /// <param name="wParam">追加の情報。</param>
    /// <param name="lParam">追加の情報。</param>
    /// <param name="handled">処理したかどうか。</param>
    /// <returns>メッセージの戻り値。</returns>
    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            // Alt を含むホットキーで呼び出すとシステムメニューが開こうとし、直後の1文字目が奪われる
            case User32.WM_SYSCOMMAND when ((long)wParam & 0xFFF0) == User32.SC_KEYMENU:
                handled = true;
                break;

            // Alt+F4 などで閉じられても、窓は捨てずに隠すだけにする
            case User32.WM_CLOSE:
                handled = true;
                Close();
                break;
        }

        return 0;
    }
}
