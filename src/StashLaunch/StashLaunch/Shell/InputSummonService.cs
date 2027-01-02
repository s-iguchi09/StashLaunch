using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace StashLaunch.Shell;

/// <summary>
/// Ctrl の2回押し、ホイールクリック、デスクトップのダブルクリックを知らせる。設定で使うようにしたものだけを受け取る。
/// </summary>
/// <remarks>
/// キーやマウスのフックは使わない。フックは、入力のたびにこのアプリの処理を待たせるため、カーソルやキーが遅れるおそれがある。
/// Raw Input は入力の写しが届くだけなので、処理が遅れても入力には関わらない。その代わり、ほかのアプリに届く入力は止められない。
/// 押したキーは、Ctrl かどうかを見るだけで、残さない。
/// </remarks>
/// <param name="logger">ログの出力先。</param>
public sealed class InputSummonService(ILogger<InputSummonService> logger) : IDisposable
{
    /// <summary>ホイールクリックで、同じ場所とみなす動きの幅(物理ピクセル)。</summary>
    private const int WheelClickTolerance = 8;

    /// <summary>
    /// 入力してから処理するまでに、これより長くかかった入力は数えない(ミリ秒)。
    /// 押しているキーやカーソルの位置は今のものしか読めず、遅れると入力したときのものと違ってしまうため。
    /// 応えないエクスプローラーを待った後で、溜まっていた操作のウィンドウが急に出るのも防ぐ。
    /// </summary>
    private const int MaxDelay = 100;

    /// <summary>マウスのボタン。</summary>
    private static readonly int[] MouseButtons =
        [User32.VK_LBUTTON, User32.VK_RBUTTON, User32.VK_MBUTTON, User32.VK_XBUTTON1, User32.VK_XBUTTON2];

    /// <summary>呼び出しの操作をしたことの通知元。</summary>
    private readonly Subject<InputSummon> _summoned = new();

    /// <summary>Ctrl の2回押しの判断。</summary>
    private readonly DoubleTapDetector _doubleTap = new();

    /// <summary>Ctrl のほかに押しているキー。</summary>
    private readonly HeldKeys _heldKeys = new(IsPressed);

    /// <summary>ホイールクリックの判断。</summary>
    private readonly ClickDetector _wheelClick = new(
        count: 1,
        () => new ClickLimits(MaxGap: 0, Gap: default, Drag: (WheelClickTolerance, WheelClickTolerance)));

    /// <summary>デスクトップのダブルクリックの判断。</summary>
    private readonly ClickDetector _desktopClick = new(count: 2, ReadDoubleClickLimits);

    /// <summary>入力を受け取るスレッド。使う設定に初めてなったときに作る。</summary>
    private Dispatcher? _dispatcher;

    /// <summary>入力を受け取るウィンドウ。受け取るスレッドだけで使う。</summary>
    private HwndSource? _source;

    /// <summary>受け取る操作。受け取るスレッドだけで使う。</summary>
    private Gestures _gestures;

    /// <summary>最後に <see cref="Apply"/> で渡された、受け取る操作。</summary>
    private Gestures _applied;

    /// <summary>呼び出しの操作をした。受け取るスレッドで流れる。</summary>
    public Observable<InputSummon> Summoned => _summoned;

    /// <summary>
    /// 設定に合わせて、受け取る操作を変える。変わらなければ何もしない。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="settings">設定。</param>
    public void Apply(AppSettings settings)
    {
        var gestures = new Gestures(settings.SummonByDoubleTap, settings.SummonByWheelClick, settings.SummonByDesktopDoubleClick);
        if (gestures == _applied)
            return;

        _applied = gestures;
        _dispatcher ??= StartThread();

        // 登録と解除の順番が入れ替わらないよう、同じスレッドで順に行う
        _dispatcher.BeginInvoke(() => Register(gestures));
    }

    /// <summary>
    /// 受け取りをやめて、スレッドを終える。
    /// </summary>
    public void Dispose()
    {
        _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        _summoned.Dispose();
    }

    /// <summary>
    /// 入力を受け取るスレッドを始める。
    /// </summary>
    /// <returns>スレッドの Dispatcher。</returns>
    private static Dispatcher StartThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "InputSummon",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// 受け取る入力を、操作に合わせて登録し直す。受け取るスレッドで呼ぶ。
    /// </summary>
    /// <param name="gestures">受け取る操作。</param>
    private void Register(Gestures gestures)
    {
        try
        {
            if (_source is null)
            {
                _source = new HwndSource(new HwndSourceParameters("StashLaunch.InputSummon") { ParentWindow = User32.HWND_MESSAGE, WindowStyle = 0 });
                _source.AddHook(OnMessage);
            }

            _gestures = gestures;
            _doubleTap.Reset();
            _heldKeys.Clear();
            _wheelClick.Cancel();
            _desktopClick.Cancel();

            // Ctrl を押しながらのクリックを見分けるため、Ctrl の2回押しだけを使うときもマウスを受け取る
            var isRegistered = RegisterDevice(User32.HID_USAGE_GENERIC_MOUSE, gestures != default)
                & RegisterDevice(User32.HID_USAGE_GENERIC_KEYBOARD, gestures.DoubleTap);
            if (isRegistered)
                logger.LogInformation("呼び出しの操作を変えました。{Gestures}", gestures);
            else
                logger.LogWarning("キーやマウスの入力を受け取れません。{Gestures} エラー {Error}", gestures, Marshal.GetLastPInvokeError());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "呼び出しの操作を変えられませんでした。");
        }
    }

    /// <summary>
    /// キーボードかマウスの入力の受け取りを、始めるかやめる。
    /// </summary>
    /// <param name="usage">機器の種類。</param>
    /// <param name="isEnabled">受け取るかどうか。</param>
    /// <returns>できたら <see langword="true"/>。</returns>
    private bool RegisterDevice(ushort usage, bool isEnabled)
    {
        var device = new RawInputDevice
        {
            UsagePage = User32.HID_USAGE_PAGE_GENERIC,
            Usage = usage,
            Flags = isEnabled ? User32.RIDEV_INPUTSINK : User32.RIDEV_REMOVE,
            Target = isEnabled ? _source!.Handle : 0,
        };
        return User32.RegisterRawInputDevices([device], 1, Marshal.SizeOf<RawInputDevice>());
    }

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    /// <param name="message">メッセージの番号。</param>
    /// <param name="wParam">追加の情報。</param>
    /// <param name="lParam">入力のハンドル。</param>
    /// <param name="handled">処理したかどうか。後始末を Windows に任せるので、変えない。</param>
    /// <returns>メッセージの戻り値。</returns>
    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != User32.WM_INPUT)
            return 0;

        try
        {
            var size = Marshal.SizeOf<RawInput>();
            if (User32.GetRawInputData(lParam, User32.RID_INPUT, out var input, ref size, Marshal.SizeOf<RawInputHeader>()) <= 0)
                return 0;

            var time = User32.GetMessageTime();
            var isLate = unchecked(Environment.TickCount - time) > MaxDelay;
            if (input.Header.Type == User32.RIM_TYPEKEYBOARD)
                OnKey(input.Data.Keyboard, time, isLate);
            else if (input.Header.Type == User32.RIM_TYPEMOUSE && input.Data.Mouse.ButtonFlags != 0)
                OnMouseButton(input.Data.Mouse.ButtonFlags, time, isLate);
            else if (_wheelClick.IsPressed || _desktopClick.IsPressed)
                OnMouseMove(isLate);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "キーやマウスの入力を処理できませんでした。");
        }

        return 0;
    }

    /// <summary>
    /// キーの入力から、Ctrl の2回押しを見つける。
    /// </summary>
    /// <param name="key">キーの入力。</param>
    /// <param name="time">入力の時刻(ミリ秒)。</param>
    /// <param name="isLate">入力してから時間が経っているかどうか。</param>
    private void OnKey(RawKeyboard key, int time, bool isLate)
    {
        // 0xFF は、特別なキーの前に Windows が足す、対応するキーのない入力
        if (key.VirtualKey == 0xFF)
            return;

        var isDown = (key.Flags & User32.RI_KEY_BREAK) == 0;
        if (key.VirtualKey != User32.VK_CONTROL)
        {
            if (isDown)
            {
                _heldKeys.Press(key.VirtualKey);
                _doubleTap.Cancel();
            }
            else
            {
                _heldKeys.Release(key.VirtualKey);
            }
        }
        else if (isDown)
        {
            // ドラッグしながらコピーと移動を切り替えるときなど、前から押しているものがあれば数えない
            _doubleTap.Press(time, isAlone: !isLate && !_heldKeys.Any() && !IsModifierPressed() && !IsMouseButtonPressed(except: 0));
        }
        else if (_doubleTap.Release(time) && !isLate)
        {
            Summon(SummonMethod.DoubleTap, time);
        }
    }

    /// <summary>
    /// ボタンを押している間のカーソルの動きを、クリックの判断に渡す。
    /// </summary>
    /// <param name="isLate">入力してから時間が経っているかどうか。</param>
    private void OnMouseMove(bool isLate)
    {
        if (isLate || !User32.GetCursorPos(out var cursor))
        {
            CancelClicks();
            return;
        }

        _wheelClick.Move(cursor.X, cursor.Y);
        _desktopClick.Move(cursor.X, cursor.Y);
    }

    /// <summary>
    /// マウスのボタンとホイールの入力から、ホイールクリックとデスクトップのダブルクリックを見つける。
    /// </summary>
    /// <param name="flags">押したか放したボタンの種類。</param>
    /// <param name="time">入力の時刻(ミリ秒)。</param>
    /// <param name="isLate">入力してから時間が経っているかどうか。</param>
    private void OnMouseButton(ushort flags, int time, bool isLate)
    {
        _doubleTap.Cancel();
        if (isLate || !User32.GetCursorPos(out var cursor))
        {
            CancelClicks();
            return;
        }

        // Raw Input は、左右のボタンを入れ替える設定をしていても、実際に押したほうのボタンを伝える
        var isSwapped = User32.GetSystemMetrics(User32.SM_SWAPBUTTON) != 0;
        var primaryDown = isSwapped ? User32.RI_MOUSE_RIGHT_BUTTON_DOWN : User32.RI_MOUSE_LEFT_BUTTON_DOWN;
        var primaryUp = isSwapped ? User32.RI_MOUSE_RIGHT_BUTTON_UP : User32.RI_MOUSE_LEFT_BUTTON_UP;

        // 1つの入力に、ほかのボタンやホイールの操作も入っていることがある。そのときは数えないよう、全体が一致するかを見る
        if (_gestures.WheelClick)
        {
            if (flags == User32.RI_MOUSE_MIDDLE_BUTTON_DOWN && !IsMouseButtonPressed(except: User32.VK_MBUTTON))
                _wheelClick.Press(time, cursor.X, cursor.Y);
            else if (flags != User32.RI_MOUSE_MIDDLE_BUTTON_UP)
                _wheelClick.Cancel();
            else if (_wheelClick.Release(time, cursor.X, cursor.Y))
                Summon(SummonMethod.Mouse, time);
        }

        if (_gestures.DesktopDoubleClick)
        {
            // アイコンのダブルクリックで開いたウィンドウに隠れる前に調べられるよう、放したときではなく押したときに調べる
            var primaryKey = isSwapped ? User32.VK_RBUTTON : User32.VK_LBUTTON;
            if (flags == primaryDown && !IsMouseButtonPressed(primaryKey) && DesktopHitTest.IsEmpty(cursor))
                _desktopClick.Press(time, cursor.X, cursor.Y);
            else if (flags != primaryUp)
                _desktopClick.Cancel();
            else if (_desktopClick.Release(time, cursor.X, cursor.Y))
                Summon(SummonMethod.Mouse, time);
        }
    }

    /// <summary>
    /// ホイールクリックとデスクトップのダブルクリックを、初めから数え直す。
    /// </summary>
    private void CancelClicks()
    {
        _wheelClick.Cancel();
        _desktopClick.Cancel();
    }

    /// <summary>
    /// 呼び出しの操作をしたことを知らせる。
    /// </summary>
    /// <param name="method">呼び出した方法。</param>
    /// <param name="time">操作の時刻(ミリ秒)。</param>
    private void Summon(SummonMethod method, int time)
    {
        logger.LogDebug("キーかマウスの操作で呼び出します。{Method}", method);
        _summoned.OnNext(new InputSummon(method, time));
    }

    /// <summary>
    /// ダブルクリックとみなす範囲を、Windows の設定から読む。設定は範囲の幅と高さなので、中心からの長さに直す。
    /// </summary>
    /// <returns>ダブルクリックとみなす範囲。</returns>
    private static ClickLimits ReadDoubleClickLimits() => new(
        (int)User32.GetDoubleClickTime(),
        (User32.GetSystemMetrics(User32.SM_CXDOUBLECLK) / 2, User32.GetSystemMetrics(User32.SM_CYDOUBLECLK) / 2),
        (User32.GetSystemMetrics(User32.SM_CXDRAG), User32.GetSystemMetrics(User32.SM_CYDRAG)));

    /// <summary>
    /// Shift、Alt、Windows キーのどれかを押しているかどうかを返す。
    /// </summary>
    /// <returns>押していれば <see langword="true"/>。</returns>
    private static bool IsModifierPressed() =>
        IsPressed(User32.VK_SHIFT) || IsPressed(User32.VK_MENU) || IsPressed(User32.VK_LWIN) || IsPressed(User32.VK_RWIN);

    /// <summary>
    /// マウスのボタンのどれかを押しているかどうかを返す。
    /// </summary>
    /// <param name="except">除くボタンの仮想キー。なければ 0。</param>
    /// <returns>押していれば <see langword="true"/>。</returns>
    private static bool IsMouseButtonPressed(int except) =>
        MouseButtons.Any(button => button != except && IsPressed(button));

    /// <summary>
    /// キーかマウスのボタンをいま押しているかどうかを返す。
    /// </summary>
    /// <param name="virtualKey">仮想キー。</param>
    /// <returns>押していれば <see langword="true"/>。</returns>
    private static bool IsPressed(int virtualKey) => User32.GetAsyncKeyState(virtualKey) < 0;

    /// <summary>
    /// 受け取る操作。
    /// </summary>
    /// <param name="DoubleTap">Ctrl の2回押し。</param>
    /// <param name="WheelClick">ホイールクリック。</param>
    /// <param name="DesktopDoubleClick">デスクトップのダブルクリック。</param>
    private readonly record struct Gestures(bool DoubleTap, bool WheelClick, bool DesktopDoubleClick);
}

/// <summary>
/// キーやマウスでの呼び出しの操作。
/// </summary>
/// <param name="Method">呼び出した方法。</param>
/// <param name="Time">操作の時刻(ミリ秒)。<see cref="Environment.TickCount"/> と比べられる。</param>
public readonly record struct InputSummon(SummonMethod Method, int Time);
