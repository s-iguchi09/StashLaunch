using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// ウィンドウの見た目を決める DWM の機能。
/// </summary>
internal static class Dwmapi
{
    /// <summary>ウィンドウを見えなくする属性。ウィンドウは表示中の扱いのまま、描画も続く。</summary>
    private const int DWMWA_CLOAK = 13;

    /// <summary>ウィンドウの角の形の属性。</summary>
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    /// <summary>背景の素材の属性。</summary>
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    /// <summary>角を丸くする。</summary>
    private const int DWMWCP_ROUND = 2;

    /// <summary>背景を Acrylic にする。</summary>
    private const int DWMSBT_TRANSIENTWINDOW = 3;

    /// <summary>
    /// ウィンドウを見えなくする、または見えるようにする。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    /// <param name="cloaked">見えなくするなら <see langword="true"/>。</param>
    public static void SetCloak(nint window, bool cloaked) =>
        Marshal.ThrowExceptionForHR(Set(window, DWMWA_CLOAK, cloaked ? 1 : 0));

    /// <summary>
    /// 角を丸くする。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    public static void SetRoundCorner(nint window) => Set(window, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND);

    /// <summary>
    /// 背景を Acrylic にする。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    public static void SetAcrylic(nint window) => Set(window, DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_TRANSIENTWINDOW);

    /// <summary>
    /// 属性を設定する。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    /// <param name="attribute">属性の番号。</param>
    /// <param name="value">値。</param>
    /// <returns>HRESULT。</returns>
    private static int Set(nint window, int attribute, int value) =>
        DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));

    /// <summary>ウィンドウの属性を設定する。</summary>
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
