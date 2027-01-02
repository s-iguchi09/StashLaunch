using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;

namespace StashLaunch.Shell;

/// <summary>
/// 全画面のアプリ(ゲーム、動画、発表など)を使っているかどうかを調べる。
/// </summary>
internal static class FullScreenDetector
{
    /// <summary>
    /// カーソルのある画面で、全画面のアプリを使っているか、画面がロックされているかを返す。
    /// </summary>
    /// <returns>使っていれば <see langword="true"/>。カーソルや画面の情報を読めないときも <see langword="true"/>。</returns>
    public static bool IsFullScreenAtCursor()
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return !User32.GetCursorPos(out var cursor)
            || !User32.GetMonitorInfoW(User32.MonitorFromPoint(cursor, User32.MONITOR_DEFAULTTONEAREST), ref info)
            || IsFullScreen(cursor, info.Monitor);
    }

    /// <summary>
    /// 前面のウィンドウが、カーソルのある画面かどうかに関わらず、全画面のアプリのウィンドウかどうかを返す。
    /// キーでの呼び出しは、カーソルを別の画面に置いたまま、前面のアプリを操作している間にも起きる。
    /// </summary>
    /// <returns>全画面のアプリのウィンドウなら <see langword="true"/>。</returns>
    public static bool IsForegroundFullScreen()
    {
        var window = User32.GetForegroundWindow();
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return window != 0
            && User32.GetMonitorInfoW(User32.MonitorFromWindow(window, User32.MONITOR_DEFAULTTONEAREST), ref info)
            && Covers(window, info.Monitor);
    }

    /// <summary>
    /// 全画面のアプリを使っているか、画面がロックされているかを返す。
    /// </summary>
    /// <param name="cursor">カーソルの位置。</param>
    /// <param name="monitor">カーソルのある画面の範囲。</param>
    /// <returns>使っていれば <see langword="true"/>。</returns>
    public static bool IsFullScreen(NativePoint cursor, NativeRect monitor)
    {
        // 前面の全画面のアプリは、Windows がお知らせを控えるかどうかの判断と同じ方法で見つける
        if (Shell32.SHQueryUserNotificationState(out var state) == 0
            && state is Shell32.QUNS_NOT_PRESENT
                or Shell32.QUNS_BUSY
                or Shell32.QUNS_RUNNING_D3D_FULL_SCREEN
                or Shell32.QUNS_PRESENTATION_MODE)
            return true;

        // 前面でなくても、カーソルのある画面いっぱいに動画などを出していれば、邪魔をしない
        return Covers(User32.GetForegroundWindow(), monitor)
            || Covers(User32.GetAncestor(User32.WindowFromPoint(cursor), User32.GA_ROOT), monitor);
    }

    /// <summary>
    /// ウィンドウが、タスクバーの部分も含めて画面を覆う全画面のウィンドウかどうかを返す。デスクトップと、最大化しただけのウィンドウは除く。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <param name="monitor">画面の範囲。</param>
    /// <returns>全画面のウィンドウなら <see langword="true"/>。</returns>
    private static bool Covers(nint window, NativeRect monitor)
    {
        if (window == 0
            || !User32.GetWindowRect(window, out var rect)
            || rect.Left > monitor.Left
            || rect.Top > monitor.Top
            || rect.Right < monitor.Right
            || rect.Bottom < monitor.Bottom)
            return false;

        // タスクバーを自動で隠していると、最大化したウィンドウも画面全体を覆う。最大化したウィンドウには、タイトルバーのスタイルが残っている
        var style = (long)User32.GetWindowLongPtrW(window, User32.GWL_STYLE);
        if ((style & User32.WS_MAXIMIZE) != 0 && (style & User32.WS_CAPTION) == User32.WS_CAPTION)
            return false;

        var name = new char[64];
        var length = User32.GetClassNameW(window, name, name.Length);
        return new string(name, 0, length) is not ("Progman" or "WorkerW");
    }
}
