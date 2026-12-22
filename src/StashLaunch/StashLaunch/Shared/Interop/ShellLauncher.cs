using System.IO;
using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// エクスプローラーのプロセスに、プログラムの起動を頼む。
/// </summary>
/// <remarks>
/// パッケージの環境で動くプロセスが起動した子は、同じ環境に入る。デスクトップの窓を持つエクスプローラーに
/// <c>IShellDispatch2.ShellExecute</c> を呼ばせると、子はエクスプローラーのものになり、パッケージの外で動く。
/// </remarks>
internal static class ShellLauncher
{
    /// <summary>ShellWindows のクラス ID。</summary>
    private static readonly Guid ShellWindowsClassId = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

    /// <summary>SID_STopLevelBrowser: いちばん外側のブラウザー(ここではデスクトップ)を表すサービス。</summary>
    private static readonly Guid TopLevelBrowserServiceId = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    /// <summary>IShellBrowser のインターフェイス ID。</summary>
    private static readonly Guid ShellBrowserInterfaceId = new("000214E2-0000-0000-C000-000000000046");

    /// <summary>IDispatch のインターフェイス ID。</summary>
    private static readonly Guid DispatchInterfaceId = new("00020400-0000-0000-C000-000000000046");

    /// <summary>ShellWindows.FindWindowSW: デスクトップを探す。</summary>
    private const int SWC_DESKTOP = 8;

    /// <summary>ShellWindows.FindWindowSW: IDispatch を返してもらう。</summary>
    private const int SWFO_NEEDDISPATCH = 1;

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
        var shellWindows = Activator.CreateInstance(Type.GetTypeFromCLSID(ShellWindowsClassId, throwOnError: true)!)!;
        object? desktopBrowser = null;
        IShellBrowser? browser = null;
        IShellView? view = null;
        object? folderView = null;
        object? application = null;
        try
        {
            object location = 0; // CSIDL_DESKTOP
            object root = Type.Missing;
            desktopBrowser = ((dynamic)shellWindows).FindWindowSW(ref location, ref root, SWC_DESKTOP, out int window, SWFO_NEEDDISPATCH)
                ?? throw new InvalidOperationException("デスクトップが見つかりません。");

            var serviceProvider = (IServiceProvider)desktopBrowser;
            Marshal.ThrowExceptionForHR(serviceProvider.QueryService(TopLevelBrowserServiceId, ShellBrowserInterfaceId, out var browserObject));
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

    /// <summary>
    /// COM のサービスを問い合わせるインターフェイス(IServiceProvider)。
    /// </summary>
    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        /// <summary>
        /// サービスを問い合わせる。
        /// </summary>
        /// <param name="service">サービスの ID。</param>
        /// <param name="interfaceId">欲しいインターフェイスの ID。</param>
        /// <param name="result">見つかったインターフェイス。</param>
        /// <returns>HRESULT。</returns>
        [PreserveSig]
        int QueryService(in Guid service, in Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object result);
    }

    /// <summary>
    /// エクスプローラーの窓(ここではデスクトップ)。使わないメソッドも、並びを合わせるために宣言する。
    /// </summary>
    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        /// <summary>IOleWindow.GetWindow(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int GetWindow(out nint window);

        /// <summary>IOleWindow.ContextSensitiveHelp(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int ContextSensitiveHelp(int enterMode);

        /// <summary>InsertMenusSB(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int InsertMenusSB(nint menu, nint widths);

        /// <summary>SetMenuSB(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int SetMenuSB(nint menu, nint menuDescriptor, nint activeObject);

        /// <summary>RemoveMenusSB(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int RemoveMenusSB(nint menu);

        /// <summary>SetStatusTextSB(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int SetStatusTextSB(nint text);

        /// <summary>EnableModelessSB(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int EnableModelessSB(int enable);

        /// <summary>TranslateAcceleratorSB(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int TranslateAcceleratorSB(nint message, ushort id);

        /// <summary>BrowseObject(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int BrowseObject(nint idList, uint flags);

        /// <summary>GetViewStateStream(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int GetViewStateStream(uint mode, out nint stream);

        /// <summary>GetControlWindow(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int GetControlWindow(uint id, out nint window);

        /// <summary>SendControlMsg(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int SendControlMsg(uint id, uint message, nint wParam, nint lParam, out nint result);

        /// <summary>
        /// 今のビューを返す。
        /// </summary>
        /// <param name="view">ビュー。</param>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int QueryActiveShellView(out IShellView view);
    }

    /// <summary>
    /// エクスプローラーのビュー。使わないメソッドも、並びを合わせるために宣言する。
    /// </summary>
    [ComImport]
    [Guid("000214E3-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        /// <summary>IOleWindow.GetWindow(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int GetWindow(out nint window);

        /// <summary>IOleWindow.ContextSensitiveHelp(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int ContextSensitiveHelp(int enterMode);

        /// <summary>TranslateAccelerator(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int TranslateAccelerator(nint message);

        /// <summary>EnableModeless(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int EnableModeless(int enable);

        /// <summary>UIActivate(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int UIActivate(uint state);

        /// <summary>Refresh(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int Refresh();

        /// <summary>CreateViewWindow(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int CreateViewWindow(nint previous, nint settings, nint browser, nint rect, out nint window);

        /// <summary>DestroyViewWindow(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int DestroyViewWindow();

        /// <summary>GetCurrentInfo(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int GetCurrentInfo(nint settings);

        /// <summary>AddPropertySheetPages(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int AddPropertySheetPages(uint reserved, nint callback, nint lParam);

        /// <summary>SaveViewState(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int SaveViewState();

        /// <summary>SelectItem(使わない)。</summary>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int SelectItem(nint idList, uint flags);

        /// <summary>
        /// ビューの項目や背景を、指定のインターフェイスで返す。
        /// </summary>
        /// <param name="item">どの項目か。</param>
        /// <param name="interfaceId">欲しいインターフェイスの ID。</param>
        /// <param name="result">見つかったオブジェクト。</param>
        /// <returns>HRESULT。</returns>
        [PreserveSig] int GetItemObject(uint item, in Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object result);
    }
}
