using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;

namespace StashLaunch.Shell;

/// <summary>
/// カーソルの下が、デスクトップの何もない所かどうかを調べる。
/// </summary>
internal static class DesktopHitTest
{
    /// <summary>
    /// デスクトップの、アイコンのない所かどうかを返す。
    /// </summary>
    /// <param name="point">位置。</param>
    /// <returns>何もない所なら <see langword="true"/>。ほかのウィンドウかアイコンの上、調べられないときは <see langword="false"/>。</returns>
    public static bool IsEmpty(NativePoint point)
    {
        // 名前を変えている途中の欄は、アイコンの一覧の中にある別のウィンドウなので、いちばん外のウィンドウだけでは見分けられない
        var window = User32.WindowFromPoint(point);
        if (GetClassName(User32.GetAncestor(window, User32.GA_ROOT)) is not ("Progman" or "WorkerW")
            || GetClassName(window) is not ("SysListView32" or "SHELLDLL_DefView" or "Progman" or "WorkerW"))
            return false;

        // アイコンの一覧は1つのウィンドウで、アイコンごとのウィンドウはない。読み上げのための情報から、アイコンの番号が返るかを見る
        if (User32.AccessibleObjectFromPoint(point, out var accessible, out var child) != 0)
            return false;

        if (accessible is not null)
            Marshal.ReleaseComObject(accessible);
        return child is 0;
    }

    /// <summary>
    /// ウィンドウのクラス名を返す。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <returns>クラス名。読めなければ空。</returns>
    private static string GetClassName(nint window)
    {
        var name = new char[64];
        return new string(name, 0, User32.GetClassNameW(window, name, name.Length));
    }
}
