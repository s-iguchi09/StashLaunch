using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// user32.dll などの、ウィンドウと入力に関わる関数。
/// </summary>
internal static class User32
{
    /// <summary>システムの設定が変わった通知。</summary>
    public const int WM_SETTINGCHANGE = 0x001A;

    /// <summary>キーボードの配列が変わった通知。</summary>
    public const int WM_INPUTLANGCHANGE = 0x0051;

    /// <summary>右クリックメニューの要求。</summary>
    public const int WM_CONTEXTMENU = 0x007B;

    /// <summary>システムメニューのコマンド。</summary>
    public const int WM_SYSCOMMAND = 0x0112;

    /// <summary>DWM の合成の有無が変わった通知。</summary>
    public const int WM_DWMCOMPOSITIONCHANGED = 0x031E;

    /// <summary>テーマが変わった通知。</summary>
    public const int WM_THEMECHANGED = 0x031A;

    /// <summary>ホットキーが押された通知。</summary>
    public const int WM_HOTKEY = 0x0312;

    /// <summary>スキャンコードを仮想キーコードに変える(左右の区別あり)。</summary>
    public const uint MAPVK_VSC_TO_VK_EX = 3;

    /// <summary>キーを文字に変えるときに、デッドキーなどの入力の途中の状態を変えない。</summary>
    public const uint TOUNICODE_KEEP_STATE = 4;

    /// <summary>アプリが独自に使えるメッセージの先頭。</summary>
    public const int WM_APP = 0x8000;

    /// <summary>キー操作でシステムメニューを開くコマンド。</summary>
    public const int SC_KEYMENU = 0xF100;

    /// <summary>RegisterHotKey: 押しっぱなしで繰り返さない。</summary>
    public const uint MOD_NOREPEAT = 0x4000;

    /// <summary>SetWindowPos: 重なり順を変えない。</summary>
    public const uint SWP_NOZORDER = 0x0004;

    /// <summary>SetWindowPos: アクティブにしない。</summary>
    public const uint SWP_NOACTIVATE = 0x0010;

    /// <summary>MonitorFromPoint: 該当する画面がなければ最も近い画面を返す。</summary>
    public const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>MonitorFromPoint: 該当する画面がなければプライマリ画面を返す。</summary>
    public const uint MONITOR_DEFAULTTOPRIMARY = 1;

    /// <summary>MonitorFromPoint: 該当する画面がなければ 0 を返す。</summary>
    public const uint MONITOR_DEFAULTTONULL = 0;

    /// <summary>マウスの左ボタン。</summary>
    public const int VK_LBUTTON = 0x01;

    /// <summary>マウスの右ボタン。</summary>
    public const int VK_RBUTTON = 0x02;

    /// <summary>マウスの中ボタン。</summary>
    public const int VK_MBUTTON = 0x04;

    /// <summary>マウスの「戻る」ボタン。</summary>
    public const int VK_XBUTTON1 = 0x05;

    /// <summary>マウスの「進む」ボタン。</summary>
    public const int VK_XBUTTON2 = 0x06;

    /// <summary>Shift キー。</summary>
    public const int VK_SHIFT = 0x10;

    /// <summary>Ctrl キー。</summary>
    public const int VK_CONTROL = 0x11;

    /// <summary>Alt キー。</summary>
    public const int VK_MENU = 0x12;

    /// <summary>左の Windows キー。</summary>
    public const int VK_LWIN = 0x5B;

    /// <summary>右の Windows キー。</summary>
    public const int VK_RWIN = 0x5C;

    /// <summary>Raw Input が届いた通知。</summary>
    public const int WM_INPUT = 0x00FF;

    /// <summary>メッセージを受け取るだけのウィンドウの親。</summary>
    public const nint HWND_MESSAGE = -3;

    /// <summary>前面のウィンドウの切り替えを止める。</summary>
    public const uint LSFW_LOCK = 1;

    /// <summary>前面のウィンドウの切り替えを、またできるようにする。</summary>
    public const uint LSFW_UNLOCK = 2;

    /// <summary>
    /// アプリが前面のウィンドウを切り替えられないようにする。止めている間も、利用者が Alt を押すかウィンドウをクリックすれば解ける。
    /// </summary>
    /// <param name="lockCode">止めるか、解くか。</param>
    /// <returns>変えられたら <see langword="true"/>。前面に出る権利がないと失敗する。</returns>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool LockSetForegroundWindow(uint lockCode);

    /// <summary>Raw Input: キーボードやマウスの分類。</summary>
    public const ushort HID_USAGE_PAGE_GENERIC = 1;

    /// <summary>Raw Input: マウス。</summary>
    public const ushort HID_USAGE_GENERIC_MOUSE = 2;

    /// <summary>Raw Input: キーボード。</summary>
    public const ushort HID_USAGE_GENERIC_KEYBOARD = 6;

    /// <summary>Raw Input: 受け取りをやめる。</summary>
    public const uint RIDEV_REMOVE = 0x0001;

    /// <summary>Raw Input: 前面でなくても受け取る。</summary>
    public const uint RIDEV_INPUTSINK = 0x0100;

    /// <summary>Raw Input: 入力の中身を読む。</summary>
    public const uint RID_INPUT = 0x10000003;

    /// <summary>Raw Input: マウスの入力。</summary>
    public const uint RIM_TYPEMOUSE = 0;

    /// <summary>Raw Input: キーボードの入力。</summary>
    public const uint RIM_TYPEKEYBOARD = 1;

    /// <summary>Raw Input: キーを放した。</summary>
    public const ushort RI_KEY_BREAK = 1;

    /// <summary>Raw Input: 左ボタンを押した。</summary>
    public const ushort RI_MOUSE_LEFT_BUTTON_DOWN = 0x0001;

    /// <summary>Raw Input: 左ボタンを放した。</summary>
    public const ushort RI_MOUSE_LEFT_BUTTON_UP = 0x0002;

    /// <summary>Raw Input: 右ボタンを押した。</summary>
    public const ushort RI_MOUSE_RIGHT_BUTTON_DOWN = 0x0004;

    /// <summary>Raw Input: 右ボタンを放した。</summary>
    public const ushort RI_MOUSE_RIGHT_BUTTON_UP = 0x0008;

    /// <summary>Raw Input: 中ボタンを押した。</summary>
    public const ushort RI_MOUSE_MIDDLE_BUTTON_DOWN = 0x0010;

    /// <summary>Raw Input: 中ボタンを放した。</summary>
    public const ushort RI_MOUSE_MIDDLE_BUTTON_UP = 0x0020;

    /// <summary>GetSystemMetrics: 左右のボタンを入れ替えているか。</summary>
    public const int SM_SWAPBUTTON = 23;

    /// <summary>GetSystemMetrics: ドラッグとみなすまでに横へ動く長さ。</summary>
    public const int SM_CXDRAG = 68;

    /// <summary>GetSystemMetrics: ドラッグとみなすまでに縦へ動く長さ。</summary>
    public const int SM_CYDRAG = 69;

    /// <summary>GetSystemMetrics: ダブルクリックとみなす幅。</summary>
    public const int SM_CXDOUBLECLK = 36;

    /// <summary>GetSystemMetrics: ダブルクリックとみなす高さ。</summary>
    public const int SM_CYDOUBLECLK = 37;

    /// <summary>GetAncestor: 親をたどった、いちばん外のウィンドウ。</summary>
    public const uint GA_ROOT = 2;

    /// <summary>GetWindowLongPtr: スタイル。</summary>
    public const int GWL_STYLE = -16;

    /// <summary>スタイル: 最大化しているウィンドウ。</summary>
    public const long WS_MAXIMIZE = 0x01000000;

    /// <summary>スタイル: タイトルバーのあるウィンドウ。</summary>
    public const long WS_CAPTION = 0x00C00000;

    /// <summary>GetWindowLongPtr: 拡張スタイル。</summary>
    public const int GWL_EXSTYLE = -20;

    /// <summary>拡張スタイル: タスクバーと Alt+Tab に出さないウィンドウ。</summary>
    public const long WS_EX_TOOLWINDOW = 0x80;

    /// <summary>拡張スタイル: タスクバーに出すウィンドウ。</summary>
    public const long WS_EX_APPWINDOW = 0x40000;

    /// <summary>ウィンドウの属性を返す。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint GetWindowLongPtrW(nint window, int index);

    /// <summary>ウィンドウの属性を変える。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint SetWindowLongPtrW(nint window, int index, nint value);

    /// <summary>ホットキーを登録する。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    /// <summary>ホットキーの登録を解除する。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint window, int id);

    /// <summary>スレッドのキーボードの配列を返す。0 なら呼び出したスレッド。</summary>
    [DllImport("user32.dll")]
    public static extern nint GetKeyboardLayout(uint thread);

    /// <summary>指定した配列で、スキャンコードと仮想キーコードを変換する。対応するものがなければ 0 を返す。</summary>
    [DllImport("user32.dll")]
    public static extern uint MapVirtualKeyExW(uint code, uint mapType, nint layout);

    /// <summary>指定した配列で、キーを押したときの文字を返す。戻り値は文字の数。デッドキーなら負の値、文字がなければ 0。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState, [Out] char[] buffer, int bufferLength, uint flags, nint layout);

    /// <summary>前面のウィンドウを返す。</summary>
    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    /// <summary>ウィンドウを前面に出す。</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint window);

    /// <summary>指定したプロセスがウィンドウを前面に出すことを許可する。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AllowSetForegroundWindow(uint processId);

    /// <summary>ウィンドウを作ったプロセスを調べる。</summary>
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    /// <summary>ウィンドウのクラス名を調べる。終端の文字を除いた長さを返す。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int GetClassNameW(nint window, [Out] char[] name, int length);

    /// <summary>タイトルからウィンドウを探す。指定したウィンドウの次から探す。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint FindWindowExW(nint parent, nint childAfter, string? className, string? windowName);

    /// <summary>ウィンドウのタイトルを変える。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowTextW(nint window, string text);

    /// <summary>名前に対応する、システム全体で共通のメッセージ番号を返す。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint RegisterWindowMessageW(string name);

    /// <summary>メッセージを送り、処理を待たずに戻る。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    /// <summary>ウィンドウの位置と大きさを変える。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    /// <summary>ウィンドウの DPI を返す。</summary>
    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(nint window);

    /// <summary>カーソルの位置を返す。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out NativePoint point);

    /// <summary>キーやマウスのボタンが押されているかと、前に調べてから押されたかを返す。</summary>
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int virtualKey);

    /// <summary>座標にあるウィンドウを返す。</summary>
    [DllImport("user32.dll")]
    public static extern nint WindowFromPoint(NativePoint point);

    /// <summary>ウィンドウの親をたどる。</summary>
    [DllImport("user32.dll")]
    public static extern nint GetAncestor(nint window, uint flags);

    /// <summary>ウィンドウのある画面を返す。</summary>
    [DllImport("user32.dll")]
    public static extern nint MonitorFromWindow(nint window, uint flags);

    /// <summary>ダブルクリックとみなす間隔(ミリ秒)を返す。</summary>
    [DllImport("user32.dll")]
    public static extern uint GetDoubleClickTime();

    /// <summary>処理中のメッセージの時刻(ミリ秒)を返す。</summary>
    [DllImport("user32.dll")]
    public static extern int GetMessageTime();

    /// <summary>Raw Input の受け取りを始めるかやめる。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, int size);

    /// <summary>Raw Input の中身を読む。読んだ大きさを返す。失敗したら -1。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetRawInputData(nint input, uint command, out RawInput data, ref int size, int headerSize);

    /// <summary>座標にある、読み上げのための情報を返す。一覧の中の項目なら、その番号も返す。</summary>
    [DllImport("oleacc.dll")]
    public static extern int AccessibleObjectFromPoint(
        NativePoint point,
        [MarshalAs(UnmanagedType.IUnknown)] out object? accessible,
        [MarshalAs(UnmanagedType.Struct)] out object? child);

    /// <summary>入力を送る。送れた数を返す。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint count, [In] MouseInput[] inputs, int size);

    /// <summary>ウィンドウの範囲を画面の座標で読む。</summary>
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(nint window, out NativeRect rect);

    /// <summary>座標のある画面を返す。</summary>
    [DllImport("user32.dll")]
    public static extern nint MonitorFromPoint(NativePoint point, uint flags);

    /// <summary>画面の情報を返す。</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    /// <summary>画面の DPI を返す。</summary>
    [DllImport("shcore.dll")]
    public static extern int GetDpiForMonitor(nint monitor, int dpiType, out uint dpiX, out uint dpiY);

    /// <summary>実行ファイルに埋め込まれたアイコンなどを読み込む。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint LoadImageW(nint instance, nint name, uint type, int width, int height, uint flags);

    /// <summary>アイコンを破棄する。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(nint icon);

    /// <summary>画面の部品の大きさなどを返す。</summary>
    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    /// <summary>実行中のモジュールのハンドルを返す。</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint GetModuleHandleW(string? moduleName);
}

/// <summary>
/// 画面上の座標(物理ピクセル)。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint
{
    /// <summary>横の位置。</summary>
    public int X;

    /// <summary>縦の位置。</summary>
    public int Y;
}

/// <summary>
/// SendInput に渡すマウスの入力(INPUT 構造体のうち、マウスのもの)。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MouseInput
{
    /// <summary>入力の種類。マウスは 0。</summary>
    public uint Type;

    /// <summary>64 ビットの INPUT で、種類の後ろに入る空き。</summary>
    public uint Padding;

    /// <summary>横の動き。</summary>
    public int X;

    /// <summary>縦の動き。</summary>
    public int Y;

    /// <summary>ホイールの回転など。</summary>
    public uint Data;

    /// <summary>動きやボタンの種類。</summary>
    public uint Flags;

    /// <summary>時刻。0 なら Windows が決める。</summary>
    public uint Time;

    /// <summary>追加の情報。</summary>
    public nint ExtraInfo;
}

/// <summary>
/// Raw Input を受け取る機器の種類と、受け取るウィンドウ。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RawInputDevice
{
    /// <summary>機器の分類。</summary>
    public ushort UsagePage;

    /// <summary>機器の種類。</summary>
    public ushort Usage;

    /// <summary>受け取り方。</summary>
    public uint Flags;

    /// <summary>受け取るウィンドウ。</summary>
    public nint Target;
}

/// <summary>
/// Raw Input の先頭の情報。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RawInputHeader
{
    /// <summary>入力の種類。</summary>
    public uint Type;

    /// <summary>全体の大きさ。</summary>
    public uint Size;

    /// <summary>機器。</summary>
    public nint Device;

    /// <summary>WM_INPUT の wParam。</summary>
    public nint WParam;
}

/// <summary>
/// Raw Input のマウスの入力。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RawMouse
{
    /// <summary>位置の表し方。</summary>
    public ushort Flags;

    /// <summary>後ろの項目の位置を合わせるための空き。</summary>
    public ushort Padding;

    /// <summary>押したか放したボタン。</summary>
    public ushort ButtonFlags;

    /// <summary>ホイールの回転など。</summary>
    public ushort ButtonData;

    /// <summary>ボタンの生の状態。</summary>
    public uint RawButtons;

    /// <summary>横の動き。</summary>
    public int LastX;

    /// <summary>縦の動き。</summary>
    public int LastY;

    /// <summary>追加の情報。</summary>
    public uint ExtraInformation;
}

/// <summary>
/// Raw Input のキーの入力。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RawKeyboard
{
    /// <summary>キーの位置の番号。</summary>
    public ushort MakeCode;

    /// <summary>押したか放したか。</summary>
    public ushort Flags;

    /// <summary>使わない。</summary>
    public ushort Reserved;

    /// <summary>仮想キー。</summary>
    public ushort VirtualKey;

    /// <summary>対応するメッセージ。</summary>
    public uint Message;

    /// <summary>追加の情報。</summary>
    public uint ExtraInformation;
}

/// <summary>
/// Raw Input の、種類ごとの中身。同じ場所を種類に合わせて読む。
/// </summary>
[StructLayout(LayoutKind.Explicit)]
internal struct RawInputBody
{
    /// <summary>マウスの入力。</summary>
    [FieldOffset(0)]
    public RawMouse Mouse;

    /// <summary>キーの入力。</summary>
    [FieldOffset(0)]
    public RawKeyboard Keyboard;
}

/// <summary>
/// Raw Input の1回の入力。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RawInput
{
    /// <summary>先頭の情報。</summary>
    public RawInputHeader Header;

    /// <summary>種類ごとの中身。</summary>
    public RawInputBody Data;
}

/// <summary>
/// 画面上の範囲(物理ピクセル)。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativeRect
{
    /// <summary>左端。</summary>
    public int Left;

    /// <summary>上端。</summary>
    public int Top;

    /// <summary>右端。</summary>
    public int Right;

    /// <summary>下端。</summary>
    public int Bottom;
}

/// <summary>
/// 画面の情報。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MonitorInfo
{
    /// <summary>この構造体の大きさ。</summary>
    public int Size;

    /// <summary>画面全体。</summary>
    public NativeRect Monitor;

    /// <summary>タスクバーなどを除いた作業領域。</summary>
    public NativeRect WorkArea;

    /// <summary>画面の属性。</summary>
    public uint Flags;
}
