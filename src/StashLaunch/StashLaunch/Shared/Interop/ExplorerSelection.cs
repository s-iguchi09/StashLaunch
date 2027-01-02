using System.Runtime.InteropServices;
using System.Windows;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// エクスプローラーのウィンドウやデスクトップで選んでいる項目を調べる。STA のスレッドで呼ぶ。
/// </summary>
internal static class ExplorerSelection
{
    /// <summary>エクスプローラーのタブのウィンドウのクラス名。</summary>
    private const string TabClassName = "ShellTabWindowClass";

    /// <summary>
    /// ウィンドウで選んでいるファイルとフォルダのパスを返す。
    /// </summary>
    /// <param name="window">調べるウィンドウ。エクスプローラーのウィンドウか、デスクトップ。</param>
    /// <returns>パスの一覧。エクスプローラーでもデスクトップでもないウィンドウや、何も選んでいないとき、ファイルではないもの(「PC」の中の機器など)だけを選んでいるときは空。</returns>
    /// <exception cref="COMException">エクスプローラーが応えなかったとき。</exception>
    public static IReadOnlyList<string> GetPaths(nint window)
    {
        // エクスプローラーのウィンドウでないとき(多くの場合)は、エクスプローラーに尋ねずに終える。開いているタブのウィンドウは、重なりのいちばん上にある
        var isDesktop = IsDesktop(window);
        var activeTab = isDesktop || window == 0 ? 0 : User32.FindWindowExW(window, 0, TabClassName, null);
        if (!isDesktop && activeTab == 0)
            return [];

        var shellWindows = Activator.CreateInstance(Type.GetTypeFromCLSID(ShellIds.ShellWindows, throwOnError: true)!)!;
        IShellBrowser? browser = null;
        IShellView? view = null;
        object? selection = null;
        try
        {
            browser = isDesktop ? FindDesktop(shellWindows) : FindTab(shellWindows, activeTab);
            if (browser is null || browser.QueryActiveShellView(out view) < 0)
                return [];

            // 何も選んでいないときは失敗が返る。1件ずつ尋ねるとプロセスをまたぐ呼び出しが件数分になるので、まとめて受け取る
            if (view.GetItemObject(ShellIds.SVGIO_SELECTION, ShellIds.DataObject, out selection) < 0)
                return [];

            return new DataObject(selection).GetData(DataFormats.FileDrop, autoConvert: false) as string[] ?? [];
        }
        finally
        {
            Release(selection);
            Release(view);
            Release(browser);
            Release(shellWindows);
        }
    }

    /// <summary>
    /// デスクトップのウィンドウかどうかを、クラス名で確かめる。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <returns>デスクトップなら <see langword="true"/>。</returns>
    private static bool IsDesktop(nint window)
    {
        var name = new char[256];
        var length = User32.GetClassNameW(window, name, name.Length);
        return new string(name, 0, length) is "Progman" or "WorkerW";
    }

    /// <summary>
    /// デスクトップを返す。
    /// </summary>
    /// <param name="shellWindows">エクスプローラーのウィンドウの一覧。</param>
    /// <returns>デスクトップ。見つからなければ <see langword="null"/>。</returns>
    private static IShellBrowser? FindDesktop(object shellWindows)
    {
        object location = 0; // CSIDL_DESKTOP
        object root = Type.Missing;
        object? desktop = ((dynamic)shellWindows).FindWindowSW(ref location, ref root, ShellIds.SWC_DESKTOP, out int _, ShellIds.SWFO_NEEDDISPATCH);
        try
        {
            return GetBrowser(desktop);
        }
        finally
        {
            Release(desktop);
        }
    }

    /// <summary>
    /// エクスプローラーのタブを返す。
    /// </summary>
    /// <remarks>
    /// 一覧にはタブが1つずつ入り、同じウィンドウのタブはどれも同じウィンドウのハンドル(HWND)を持つので、タブのウィンドウで見分ける。
    /// </remarks>
    /// <param name="shellWindows">エクスプローラーのウィンドウの一覧。</param>
    /// <param name="tabWindow">タブのウィンドウ。</param>
    /// <returns>タブ。見つからなければ <see langword="null"/>。</returns>
    private static IShellBrowser? FindTab(object shellWindows, nint tabWindow)
    {
        int count = ((dynamic)shellWindows).Count;
        for (var index = 0; index < count; index++)
        {
            // 調べている間に閉じたタブは null になる
            object? item = ((dynamic)shellWindows).Item(index);
            try
            {
                var browser = GetBrowser(item);
                if (browser is null)
                    continue;
                if (browser.GetWindow(out var tab) >= 0 && tab == tabWindow)
                    return browser;
                Release(browser);
            }
            finally
            {
                Release(item);
            }
        }

        return null;
    }

    /// <summary>
    /// 一覧の項目から、ビューを尋ねられるインターフェイスを取り出す。
    /// </summary>
    /// <param name="item">一覧の項目。</param>
    /// <returns>取り出したもの。取り出せなければ <see langword="null"/>。</returns>
    private static IShellBrowser? GetBrowser(object? item) =>
        item is IShellServiceProvider provider
        && provider.QueryService(ShellIds.TopLevelBrowserService, ShellIds.ShellBrowser, out var browser) >= 0
            ? browser as IShellBrowser
            : null;

    /// <summary>
    /// COM のオブジェクトを手放す。
    /// </summary>
    /// <param name="instance">手放すもの。</param>
    private static void Release(object? instance)
    {
        if (instance is not null && Marshal.IsComObject(instance))
            Marshal.ReleaseComObject(instance);
    }
}
