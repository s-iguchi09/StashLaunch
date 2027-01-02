using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// 仮想デスクトップの状態を調べる。
/// </summary>
internal sealed class VirtualDesktop
{
    /// <summary>Windows の仮想デスクトップ管理。使えない環境では <see langword="null"/>。</summary>
    private readonly IVirtualDesktopManager? _manager;

    /// <summary>
    /// 仮想デスクトップ管理を用意する。
    /// </summary>
    public VirtualDesktop()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a"));
            _manager = type is null ? null : Activator.CreateInstance(type) as IVirtualDesktopManager;
        }
        catch (COMException)
        {
            // 使えないときは、常に今のデスクトップにあるものとして扱う
        }
    }

    /// <summary>
    /// ウィンドウが、いま表示中の仮想デスクトップにあるかどうかを返す。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    /// <returns>表示中のデスクトップにある、または調べられないときは <see langword="true"/>。</returns>
    public bool IsOnCurrentDesktop(nint window) =>
        _manager is null
        || _manager.IsWindowOnCurrentVirtualDesktop(window, out var isCurrent) < 0
        || isCurrent;

    /// <summary>
    /// ウィンドウを、別のウィンドウと同じ仮想デスクトップへ移す。このプロセスのウィンドウだけを移せる。
    /// </summary>
    /// <param name="window">移すウィンドウ。</param>
    /// <param name="reference">移し先のデスクトップにあるウィンドウ。</param>
    /// <returns>移せたら <see langword="true"/>。</returns>
    public bool MoveToDesktopOf(nint window, nint reference)
    {
        if (_manager is null || reference == 0 || _manager.GetWindowDesktopId(reference, out var desktop) < 0 || desktop == Guid.Empty)
            return false;

        return _manager.MoveWindowToDesktop(window, desktop) >= 0;
    }

    /// <summary>
    /// 仮想デスクトップ管理の COM インターフェイス。
    /// </summary>
    [ComImport]
    [Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        /// <summary>ウィンドウが表示中の仮想デスクトップにあるかどうかを調べる。</summary>
        [PreserveSig]
        int IsWindowOnCurrentVirtualDesktop(nint window, [MarshalAs(UnmanagedType.Bool)] out bool isCurrent);

        /// <summary>ウィンドウのある仮想デスクトップの ID を返す。</summary>
        [PreserveSig]
        int GetWindowDesktopId(nint window, out Guid desktopId);

        /// <summary>ウィンドウを指定した仮想デスクトップへ移す。</summary>
        [PreserveSig]
        int MoveWindowToDesktop(nint window, in Guid desktopId);
    }
}
