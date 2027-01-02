using Microsoft.Extensions.Logging;
using StashLaunch.Features.Settings;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Interop;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace StashLaunch.Shell;

/// <summary>
/// <see cref="MainWindow"/> の出し入れ、位置、見た目を受け持つ。
/// 呼び出しを速くするため、隠している間もウィンドウは表示したままにし、DWM の cloak で見えなくしておく。
/// </summary>
/// <param name="window">ランチャーのウィンドウ。</param>
/// <param name="viewModel">ウィンドウの ViewModel。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class LauncherWindowService(
    MainWindow window,
    MainWindowViewModel viewModel,
    ILogger<LauncherWindowService> logger) : ILauncherWindow
{
    /// <summary>テーマの色が入れ替わったことを知るために、ウィンドウに付けておく値。</summary>
    private static readonly DependencyProperty ThemeMarkerProperty =
        DependencyProperty.RegisterAttached(
            "ThemeMarker",
            typeof(object),
            typeof(LauncherWindowService),
            new PropertyMetadata((target, _) => RestoreAcrylic((Window)target)));

    /// <summary>仮想デスクトップの状態。</summary>
    private readonly VirtualDesktop _virtualDesktop = new();

    /// <summary>ウィンドウの大きさ(拡大率100%のとき)。</summary>
    private Size _size;

    /// <summary>今の設定。ウィンドウの大きさ、出す位置を決めるのに使う。</summary>
    private AppSettings _settings = new();

    /// <summary>ウィンドウのハンドル。</summary>
    private nint _handle;

    /// <summary>マスを起動するキーを読んだときの、キーボードの配列。読んでいなければ 0。</summary>
    private nint _keyboardLayout;

    /// <summary>
    /// ウィンドウを表示しているかどうか。
    /// </summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// ウィンドウを作り、見えない状態で一度描画しておく。アプリの起動時に1回だけ呼ぶ。
    /// </summary>
    public void Prepare()
    {
        _size = new(window.Width, window.Height);
        _handle = new WindowInteropHelper(window).EnsureHandle();

        // どの仮想デスクトップにも属さないウィンドウにする。属していると、別のデスクトップで呼び出したときに
        // ウィンドウのあるデスクトップへ切り替わってしまう。
        // ShowInTaskbar="False" は WPF が隠れた親のウィンドウを付けるため使わず、WPF が付ける WS_EX_APPWINDOW も外す
        ApplyToolWindowStyle();

        var source = HwndSource.FromHwnd(_handle)!;
        source.CompositionTarget!.BackgroundColor = Colors.Transparent;
        source.AddHook(OnMessage);
        Dwmapi.SetRoundCorner(_handle);
        Dwmapi.SetAcrylic(_handle);

        // テーマが変わると、WPF はテーマの色を入れ替えてから背景を設定し直す。知らせのメッセージがこのウィンドウと WPF のどちらに先に届くかは
        // 決まっていないので、色が入れ替わったことも合図にして、WPF の処理が終わってから Acrylic に戻す
        window.SetResourceReference(ThemeMarkerProperty, "TextFillColorPrimaryBrush");

        // 自動で隠す設定で、📌のロックをしていなければ、フォーカスが外れたら隠す
        window.Deactivated += (_, _) =>
        {
            if (viewModel.HidesOnDeactivate)
                Close();
        };

        // ウィンドウを開いたままほかのアプリでコピーして戻ってくることがあるので、前面に出るたびにクリップボードを調べる。
        // 別のスレッドで調べるので、表示は待たせない
        window.Activated += (_, _) =>
        {
            if (IsOpen)
                viewModel.Clipboard.Detect();
        };

        // Alt+F4 などで閉じられても、ウィンドウは捨てずに隠すだけにする。
        // アプリの終了やログオフでは WPF が取り消しを無視して閉じるので、ここで止めても終了は妨げない。
        // WM_CLOSE をウィンドウのフックで握りつぶすと、終了時に WPF が WM_CLOSE を送り続けて終われなくなる
        window.Closing += (_, e) =>
        {
            e.Cancel = true;
            Close();
        };
        window.ShowActivated = false;
        Dwmapi.SetCloak(_handle, true);
        window.Show();
        ApplyToolWindowStyle();
        WarmUpInput();
    }

    /// <summary>
    /// 入力欄へ初めてフォーカスを移すときの準備(文字入力の仕組みの読み込みなど)を、済ませておく。済ませないと、最初の呼び出しだけ遅くなる。
    /// </summary>
    /// <remarks>
    /// 起動した直後は前面に出る権利があり、フォーカスを移すだけで、見えないウィンドウが前面になって入力を奪う。
    /// そのため、終わるまで前面の切り替えを止める。止められないのは権利がないときで、そのときは前面にならない。
    /// </remarks>
    private void WarmUpInput()
    {
        var isLocked = User32.LockSetForegroundWindow(User32.LSFW_LOCK);
        try
        {
            var box = new TextBox();
            using var source = new HwndSource(new HwndSourceParameters { ParentWindow = User32.HWND_MESSAGE, WindowStyle = 0 }) { RootVisual = box };
            Keyboard.Focus(box);
        }
        catch (Exception ex)
        {
            // 速くするためだけの準備なので、文字入力の仕組みを読み込めなくても起動は続ける
            logger.LogWarning(ex, "入力欄の準備ができませんでした。最初の表示が遅くなることがあります。");
        }
        finally
        {
            if (isLocked)
                User32.LockSetForegroundWindow(User32.LSFW_UNLOCK);
        }
    }

    /// <summary>
    /// タスクバーと Alt+Tab に出さず、どの仮想デスクトップにも属さないウィンドウにする。
    /// </summary>
    private void ApplyToolWindowStyle()
    {
        var style = (long)User32.GetWindowLongPtrW(_handle, User32.GWL_EXSTYLE);
        User32.SetWindowLongPtrW(_handle, User32.GWL_EXSTYLE, (nint)((style | User32.WS_EX_TOOLWINDOW) & ~User32.WS_EX_APPWINDOW));
    }

    /// <summary>
    /// ウィンドウを設定した位置に表示し、検索欄にフォーカスを移す。
    /// </summary>
    /// <param name="method">呼び出した方法。マウスのときは、カーソルの近くに出す。ホットキーやトレイでなければ、前面に出せないときは出さない。</param>
    public void Open(SummonMethod method = SummonMethod.Direct)
    {
        var started = Stopwatch.GetTimestamp();

        // ウィンドウは呼び出した隅に接して出るので、使っている途中でもカーソルが隅に触れる。
        // 検索欄へフォーカスを移すと、書いている途中のメモやタブの名前が確定してしまう
        if (method == SummonMethod.Mouse && IsOpen && User32.GetForegroundWindow() == _handle)
            return;

        var hasForegroundRight = method == SummonMethod.Direct;
        if (!hasForegroundRight)
            AcquireForegroundRight();
        if (IsOpen)
        {
            // 前の呼び出しで cloak を外せなかったときのため、見せる処理もやり直す
            Reveal();
            Activate();
            viewModel.Clipboard.Detect();
            return;
        }

        IsOpen = true;

        // 表示したままのウィンドウは、最後に隠したときの仮想デスクトップに残る。
        // そのまま前面に出すとデスクトップごと切り替わるため、いま前面にあるウィンドウのデスクトップへ移す。
        // 前面のウィンドウがどのデスクトップにも属さない(空のデスクトップでタスクバーが前面など)ときは、
        // 表示し直して Windows に今のデスクトップへ置かせる
        if (!_virtualDesktop.IsOnCurrentDesktop(_handle))
        {
            var isMoved = _virtualDesktop.MoveToDesktopOf(_handle, User32.GetForegroundWindow());
            if (!isMoved)
                ShowAgain();
            logger.LogInformation("ウィンドウを今の仮想デスクトップへ移しました。方法: {Method}", isMoved ? "移動" : "表示し直し");
        }

        var desktopChecked = Stopwatch.GetTimestamp();
        var isDpiChanged = MoveToMonitor(method == SummonMethod.Mouse ? WindowPosition.NearCursor : _settings.WindowPosition);
        var moved = Stopwatch.GetTimestamp();

        // 呼び出し直後の入力を受け取れるよう、見せるより先にフォーカスを移す。
        // 見せるのを先にしても速くならず、計測では入力の取りこぼしが増えた
        Activate();
        var activated = Stopwatch.GetTimestamp();

        // 前面に出せないまま見せると、ほかのウィンドウをクリックしても隠れず、邪魔になる。ホットキーと違い、出すつもりがなかったこともある
        if (!hasForegroundRight && User32.GetForegroundWindow() != _handle)
        {
            Close();
            return;
        }

        // DPI の違う画面へ移したときは、新しい DPI で描き直してから見せる
        if (isDpiChanged)
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Reveal);
        else
            Reveal();

        // 前面に出せなかったときは Activated が届かないので、ここで調べる
        if (!window.IsActive)
            viewModel.Clipboard.Detect();

        logger.LogDebug(
            "表示の処理 開始={Started} 所要={Elapsed:F1}ms 内訳: デスクトップ={Desktop:F1} 位置={Move:F1} 前面={Activate:F1} 見せる={Reveal:F1}",
            started,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            Stopwatch.GetElapsedTime(started, desktopChecked).TotalMilliseconds,
            Stopwatch.GetElapsedTime(desktopChecked, moved).TotalMilliseconds,
            Stopwatch.GetElapsedTime(moved, activated).TotalMilliseconds,
            Stopwatch.GetElapsedTime(activated).TotalMilliseconds);
    }

    /// <summary>
    /// 設定を受け取る。ウィンドウの大きさと出す位置は、次に出すときに合わせる。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="settings">設定。</param>
    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        if (!settings.AutoHide)
            viewModel.IsPinned.Value = false;
        viewModel.AutoHide.Value = settings.AutoHide;
        viewModel.Clipboard.IsEnabled = settings.DetectClipboard;
    }

    /// <summary>
    /// ウィンドウを隠し、入力を消す。
    /// </summary>
    public void Close()
    {
        if (!IsOpen)
            return;

        // cloak を掛けられなかったときは、表示中のまま扱い、次の Close でやり直せるようにする
        Dwmapi.SetCloak(_handle, true);
        IsOpen = false;
        viewModel.Reset();
        ShowAgain();
    }

    /// <summary>
    /// ウィンドウを見えるようにする。待っている間に隠されていたら何もしない。
    /// </summary>
    private void Reveal()
    {
        if (IsOpen)
            Dwmapi.SetCloak(_handle, false);
    }

    /// <summary>
    /// 見えない状態のまま、いったん非表示にしてから表示し直す。
    /// 非表示にすると、フォーカスが直前に使っていたウィンドウへ戻る。
    /// </summary>
    private void ShowAgain()
    {
        window.Hide();
        window.Show();
    }

    /// <summary>
    /// ウィンドウを前面に出す権利を得る。Windows は、最後に入力を受け取ったアプリなどにしか、ウィンドウを前面に出させない。
    /// ホットキーでは権利が付いてくるが、カーソルの位置や入力の写しを読むだけでは付かないので、動きのないマウスの入力を自分で送る。
    /// </summary>
    private static void AcquireForegroundRight() =>
        User32.SendInput(1, [default], Marshal.SizeOf<MouseInput>());

    /// <summary>
    /// ウィンドウを前面に出し、検索欄へフォーカスを移す。
    /// </summary>
    private void Activate()
    {
        User32.SetForegroundWindow(_handle);
        Keyboard.Focus(window.SearchBox);
        if (User32.GetForegroundWindow() != _handle)
            logger.LogWarning("ウィンドウを前面に出せませんでした。");
    }

    /// <summary>
    /// 指定した位置(カーソルのある画面の中央、プライマリ画面の中央、カーソルの近く)へ移し、設定と画面の大きさに合わせてウィンドウの大きさを決める。
    /// </summary>
    /// <param name="position">ウィンドウを開く位置。</param>
    /// <returns>移したことでウィンドウの DPI が変わったら <see langword="true"/>。</returns>
    private bool MoveToMonitor(WindowPosition position)
    {
        User32.GetCursorPos(out var cursor);
        var monitor = position == WindowPosition.PrimaryMonitorCenter
            ? User32.MonitorFromPoint(default, User32.MONITOR_DEFAULTTOPRIMARY)
            : User32.MonitorFromPoint(cursor, User32.MONITOR_DEFAULTTONEAREST);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!User32.GetMonitorInfoW(monitor, ref info)
            || User32.GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0)
        {
            logger.LogWarning("画面の情報を取得できないため、前回の位置に表示します。");
            return false;
        }

        var area = info.WorkArea;
        var workArea = new Int32Rect(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);

        // 列と行の数とマスの大きさからウィンドウの大きさを決める。画面に入りきらなければ行と列を減らす。
        // 列か行の数が変わったときだけ、グリッドがマスを作り直す
        var metrics = LayoutMetrics.From(_settings, WindowPlacement.ToDeviceIndependent(workArea, dpi));
        viewModel.Board.ApplyLayout(metrics, _settings.ShowLabels);
        ApplyKeyboardLayout(User32.GetKeyboardLayout(0));
        _size = new(metrics.WindowWidth, metrics.WindowHeight);

        var bounds = position == WindowPosition.NearCursor
            ? WindowPlacement.NearCursor(workArea, cursor.X, cursor.Y, _size, dpi)
            : WindowPlacement.CenterIn(workArea, _size, dpi);

        var previousDpi = User32.GetDpiForWindow(_handle);
        SetBounds(bounds);
        if (User32.GetDpiForWindow(_handle) == previousDpi)
            return false;

        // DPI の違う画面へ移ると WPF が大きさを変えるため、計算した範囲に合わせ直す
        SetBounds(bounds);
        return true;
    }

    /// <summary>
    /// マスを起動するキーを、キーボードの配列に合わせる。配列が変わったときだけ読む。
    /// </summary>
    /// <param name="layout">キーボードの配列のハンドル。</param>
    private void ApplyKeyboardLayout(nint layout)
    {
        if (_keyboardLayout == layout)
            return;

        _keyboardLayout = layout;
        viewModel.Board.ApplyKeyboard(KeyboardRows.Read(layout));
    }

    /// <summary>
    /// ウィンドウの位置と大きさを設定する。
    /// </summary>
    /// <param name="bounds">ウィンドウの範囲(物理ピクセル)。</param>
    private void SetBounds(Int32Rect bounds) =>
        User32.SetWindowPos(_handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, User32.SWP_NOZORDER | User32.SWP_NOACTIVATE);

    /// <summary>
    /// WPF の処理が終わってから、背景を Acrylic に戻す。
    /// </summary>
    /// <param name="window">ランチャーのウィンドウ。</param>
    private static void RestoreAcrylic(Window window) =>
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Dwmapi.SetAcrylic(new WindowInteropHelper(window).Handle));

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="hwnd">ウィンドウのハンドル。</param>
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

            // ウィンドウを開いている間に入力の言語を切り替えたときも、マスに出すキーを合わせる
            case User32.WM_INPUTLANGCHANGE:
                ApplyKeyboardLayout(lParam);
                break;

            // WPF が背景を設定し直すことがあるため、WPF の処理が終わってから Acrylic に戻す
            case User32.WM_SETTINGCHANGE:
            case User32.WM_THEMECHANGED:
            case User32.WM_DWMCOMPOSITIONCHANGED:
                RestoreAcrylic(window);
                break;
        }

        return 0;
    }
}
