using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// エクスプローラーのウィンドウを調べるときに使う ID と値。
/// </summary>
internal static class ShellIds
{
    /// <summary>ShellWindows のクラス ID。</summary>
    public static readonly Guid ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

    /// <summary>SID_STopLevelBrowser: いちばん外側のブラウザー(エクスプローラーのタブやデスクトップ)を表すサービス。</summary>
    public static readonly Guid TopLevelBrowserService = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    /// <summary>IShellBrowser のインターフェイス ID。</summary>
    public static readonly Guid ShellBrowser = new("000214E2-0000-0000-C000-000000000046");

    /// <summary>IDataObject のインターフェイス ID。</summary>
    public static readonly Guid DataObject = new("0000010E-0000-0000-C000-000000000046");

    /// <summary>ShellWindows.FindWindowSW: デスクトップを探す。</summary>
    public const int SWC_DESKTOP = 8;

    /// <summary>ShellWindows.FindWindowSW: IDispatch を返してもらう。</summary>
    public const int SWFO_NEEDDISPATCH = 1;

    /// <summary>IShellView.GetItemObject: 選んでいる項目。</summary>
    public const uint SVGIO_SELECTION = 1;
}

/// <summary>
/// COM のサービスを問い合わせるインターフェイス(IServiceProvider)。
/// </summary>
[ComImport]
[Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellServiceProvider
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
/// エクスプローラーのウィンドウ(タブごとに1つ)か、デスクトップ。使わないメソッドも、並びを合わせるために宣言する。
/// </summary>
[ComImport]
[Guid("000214E2-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellBrowser
{
    /// <summary>
    /// 自分のウィンドウのハンドルを返す(IOleWindow.GetWindow)。エクスプローラーでは、タブのウィンドウになる。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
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
internal interface IShellView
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
