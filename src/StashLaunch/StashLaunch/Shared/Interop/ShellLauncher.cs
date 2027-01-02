using System.IO;
using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// エクスプローラーのプロセスに、プログラムの起動を頼む。
/// </summary>
/// <remarks>
/// パッケージの環境で動くプロセスが起動した子は、同じ環境に入る。デスクトップのウィンドウを持つエクスプローラーに
/// <c>IShellDispatch2.ShellExecute</c> を呼ばせると、子はエクスプローラーのものになり、パッケージの外で動く。
/// </remarks>
internal static class ShellLauncher
{
    /// <summary>IDispatch のインターフェイス ID。</summary>
    private static readonly Guid DispatchInterfaceId = new("00020400-0000-0000-C000-000000000046");

    /// <summary>IShellView.GetItemObject: ビューの背景(フォルダーそのもの)。</summary>
    private const uint SVGIO_BACKGROUND = 0;

    /// <summary>
    /// エクスプローラーにプログラムを起動してもらう。
    /// </summary>
    /// <param name="path">実行ファイルの絶対パス。</param>
    /// <param name="arguments">コマンドラインの引数(空白を含むものは引用符で囲んでおく)。</param>
    /// <exception cref="COMException">エクスプローラーに頼めなかったとき。</exception>
    /// <exception cref="InvalidOperationException">デスクトップが見つからなかったとき。</exception>
    public static void Start(string path, string arguments)
    {
        var shellWindows = Activator.CreateInstance(Type.GetTypeFromCLSID(ShellIds.ShellWindows, throwOnError: true)!)!;
        object? desktopBrowser = null;
        IShellBrowser? browser = null;
        IShellView? view = null;
        object? folderView = null;
        object? application = null;
        try
        {
            object location = 0; // CSIDL_DESKTOP
            object root = Type.Missing;
            desktopBrowser = ((dynamic)shellWindows).FindWindowSW(ref location, ref root, ShellIds.SWC_DESKTOP, out int window, ShellIds.SWFO_NEEDDISPATCH)
                ?? throw new InvalidOperationException("デスクトップが見つかりません。");

            var serviceProvider = (IShellServiceProvider)desktopBrowser;
            Marshal.ThrowExceptionForHR(serviceProvider.QueryService(ShellIds.TopLevelBrowserService, ShellIds.ShellBrowser, out var browserObject));
            browser = (IShellBrowser)browserObject;
            Marshal.ThrowExceptionForHR(browser.QueryActiveShellView(out view));
            Marshal.ThrowExceptionForHR(view.GetItemObject(SVGIO_BACKGROUND, DispatchInterfaceId, out folderView));

            // IShellFolderViewDual.Application は IShellDispatch2 を返す
            application = ((dynamic)folderView).Application;
            ((dynamic)application).ShellExecute(path, arguments, Path.GetDirectoryName(path) ?? string.Empty, "open", 0);
        }
        finally
        {
            foreach (var instance in new[] { application, folderView, view, browser, desktopBrowser, shellWindows })
            {
                if (instance is not null && Marshal.IsComObject(instance))
                    Marshal.ReleaseComObject(instance);
            }
        }
    }
}
