using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;

namespace StashLaunch.Shell;

/// <summary>
/// カーソルの下が、デスクトップの何も無い所かどうかを調べる。
/// </summary>
internal static class DesktopHitTest
{
    /// <summary>
    /// デスクトップの、アイコンの無い所かどうかを返す。
    /// </summary>
    /// <param name="point">位置。</param>
    /// <returns>何も無い所なら <see langword="true"/>。ほかの窓かアイコンの上、調べられないときは <see langword="false"/>。</returns>
    public static bool IsEmpty(NativePoint point)
    {
        var root = User32.GetAncestor(User32.WindowFromPoint(point), User32.GA_ROOT);
        var name = new char[64];
        var length = User32.GetClassNameW(root, name, name.Length);
        if (new string(name, 0, length) is not ("Progman" or "WorkerW"))
            return false;

        // アイコンの一覧は 1 つの窓で、アイコンごとの窓は無い。読み上げのための情報から、アイコンの番号が返るかを見る
        if (User32.AccessibleObjectFromPoint(point, out var accessible, out var child) != 0)
            return false;

        if (accessible is not null)
            Marshal.ReleaseComObject(accessible);
        return child is 0;
    }
}
