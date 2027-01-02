using System.Runtime.InteropServices;

namespace StashLaunch.ShellVerifier;

/// <summary>
/// 検証に使う Windows の関数。
/// </summary>
internal static class Native
{
    /// <summary>ウィンドウが見えない理由を調べる DWM の属性。</summary>
    private const int DWMWA_CLOAKED = 14;

    /// <summary>前面のウィンドウを返す。</summary>
    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    /// <summary>タイトルからウィンドウを探す。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindowExW(nint parent, nint after, string? className, string? title);

    /// <summary>ウィンドウを作ったプロセスを調べる。</summary>
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint window, out int processId);

    /// <summary>ウィンドウが表示中の扱いかどうかを返す。</summary>
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(nint window);

    /// <summary>ウィンドウの範囲を返す。</summary>
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(nint window, out Rect rect);

    /// <summary>カーソルの位置を返す。</summary>
    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out Point point);

    /// <summary>カーソルを動かす。</summary>
    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);

    /// <summary>ウィンドウを前面に出す。</summary>
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(nint window);

    /// <summary>メッセージを送り、処理を待たずに戻る。</summary>
    [DllImport("user32.dll")]
    public static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    /// <summary>メッセージを送り、処理を待つ。</summary>
    [DllImport("user32.dll")]
    public static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    /// <summary>メッセージを送り、処理を待つ。期限を過ぎたらあきらめる。</summary>
    [DllImport("user32.dll")]
    public static extern nint SendMessageTimeoutW(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

    /// <summary>ウィンドウに結び付いた IME のウィンドウを返す。</summary>
    [DllImport("imm32.dll")]
    public static extern nint ImmGetDefaultIMEWnd(nint window);

    /// <summary>画面の描画先を取得する。</summary>
    [DllImport("user32.dll")]
    public static extern nint GetDC(nint window);

    /// <summary>画面の描画先を返却する。</summary>
    [DllImport("user32.dll")]
    public static extern int ReleaseDC(nint window, nint dc);

    /// <summary>1点の色を返す。</summary>
    [DllImport("gdi32.dll")]
    public static extern uint GetPixel(nint dc, int x, int y);

    /// <summary>描画先の複製を作る。</summary>
    [DllImport("gdi32.dll")]
    public static extern nint CreateCompatibleDC(nint dc);

    /// <summary>画像を作る。</summary>
    [DllImport("gdi32.dll")]
    public static extern nint CreateCompatibleBitmap(nint dc, int width, int height);

    /// <summary>描画先に画像を結び付ける。</summary>
    [DllImport("gdi32.dll")]
    public static extern nint SelectObject(nint dc, nint item);

    /// <summary>画像を写す。</summary>
    [DllImport("gdi32.dll")]
    public static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

    /// <summary>画像を破棄する。</summary>
    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(nint item);

    /// <summary>描画先を破棄する。</summary>
    [DllImport("gdi32.dll")]
    public static extern bool DeleteDC(nint dc);

    /// <summary>ウィンドウの属性を返す。</summary>
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    /// <summary>入力を送る。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    /// <summary>
    /// ウィンドウが利用者から見えているかどうかを返す。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <returns>見えていれば <see langword="true"/>。</returns>
    public static bool IsShown(nint window) =>
        IsWindowVisible(window) && DwmGetWindowAttribute(window, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked == 0;

    /// <summary>
    /// 入力をまとめて送る。
    /// </summary>
    /// <param name="inputs">入力。</param>
    public static void Send(params Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
            throw new InvalidOperationException("入力を送れませんでした。");
    }

    /// <summary>
    /// キーを押す、または離す入力を作る。
    /// </summary>
    /// <param name="key">仮想キーコード。</param>
    /// <param name="isUp">離すなら <see langword="true"/>。</param>
    /// <returns>入力。</returns>
    public static Input Key(int key, bool isUp = false) =>
        new() { Type = 1, Keyboard = new() { Key = (ushort)key, Flags = isUp ? 2u : 0 } };

    /// <summary>
    /// 修飾キーを押したまま最後のキーを押して離す入力を作る。
    /// </summary>
    /// <param name="keys">仮想キーコード。</param>
    /// <returns>入力。</returns>
    public static Input[] Chord(params int[] keys) =>
        [.. keys.Select(k => Key(k)), .. keys.Reverse().Select(k => Key(k, true))];

    /// <summary>
    /// 左クリックする。
    /// </summary>
    public static void Click() => Send(
        new() { Type = 0, Mouse = new() { Flags = 2 } },
        new() { Type = 0, Mouse = new() { Flags = 4 } });

    /// <summary>画面上の座標。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        /// <summary>横の位置。</summary>
        public int X;

        /// <summary>縦の位置。</summary>
        public int Y;
    }

    /// <summary>画面上の範囲。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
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

    /// <summary>1つの入力。共用体の位置はポインターの幅で変わるので、並び順と大きさは実行環境に任せる。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Input
    {
        /// <summary>種類。0 がマウス、1 がキーボード。</summary>
        public uint Type;

        /// <summary>マウスかキーボードの入力。</summary>
        public InputUnion Union;

        /// <summary>マウスの入力。</summary>
        public MouseInput Mouse
        {
            readonly get => Union.Mouse;
            set => Union.Mouse = value;
        }

        /// <summary>キーボードの入力。</summary>
        public KeyboardInput Keyboard
        {
            readonly get => Union.Keyboard;
            set => Union.Keyboard = value;
        }
    }

    /// <summary>マウスとキーボードの入力の共用体。</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        /// <summary>マウスの入力。</summary>
        [FieldOffset(0)]
        public MouseInput Mouse;

        /// <summary>キーボードの入力。</summary>
        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    /// <summary>マウスの入力。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MouseInput
    {
        /// <summary>横の移動量。</summary>
        public int X;

        /// <summary>縦の移動量。</summary>
        public int Y;

        /// <summary>追加の情報。</summary>
        public uint Data;

        /// <summary>操作の種類。</summary>
        public uint Flags;

        /// <summary>時刻。</summary>
        public uint Time;

        /// <summary>追加の情報。</summary>
        public nint Extra;
    }

    /// <summary>キーボードの入力。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardInput
    {
        /// <summary>仮想キーコード。</summary>
        public ushort Key;

        /// <summary>スキャンコード。</summary>
        public ushort Scan;

        /// <summary>操作の種類。</summary>
        public uint Flags;

        /// <summary>時刻。</summary>
        public uint Time;

        /// <summary>追加の情報。</summary>
        public nint Extra;
    }
}
