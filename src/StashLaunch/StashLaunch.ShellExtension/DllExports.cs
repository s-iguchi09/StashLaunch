using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// エクスプローラーが DLL を読み込むときに呼ぶ関数。
/// </summary>
internal static unsafe class DllExports
{
    /// <summary><see cref="StashCommand"/> のクラス ID。Package/AppxManifest.xml と同じ値にする。</summary>
    public static readonly Guid CommandClassId = new("551B9DE0-7EB7-4F38-90CF-112870800F28");

    /// <summary>続けてよい処理が無い。</summary>
    private const int S_FALSE = 1;

    /// <summary>作れるクラスではない。</summary>
    private const int CLASS_E_CLASSNOTAVAILABLE = unchecked((int)0x80040111);

    /// <summary>.NET のオブジェクトを COM オブジェクトとして渡す仕組み。</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    /// <summary>
    /// .NET のオブジェクトから、指定した COM インターフェイスを取り出す。
    /// </summary>
    /// <param name="instance">.NET のオブジェクト。</param>
    /// <param name="interfaceId">インターフェイスの ID。</param>
    /// <param name="result">取り出したインターフェイス。</param>
    /// <returns>HRESULT。</returns>
    public static int QueryInterface(object instance, in Guid interfaceId, out nint result)
    {
        var unknown = ComWrappers.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
        var hr = Marshal.QueryInterface(unknown, in interfaceId, out result);
        Marshal.Release(unknown);
        return hr;
    }

    /// <summary>
    /// クラスの工場を返す。
    /// </summary>
    /// <param name="classId">クラスの ID。</param>
    /// <param name="interfaceId">インターフェイスの ID。</param>
    /// <param name="result">工場。</param>
    /// <returns>HRESULT。</returns>
    [UnmanagedCallersOnly(EntryPoint = "DllGetClassObject")]
    private static int DllGetClassObject(Guid* classId, Guid* interfaceId, nint* result)
    {
        *result = 0;
        if (*classId != CommandClassId)
            return CLASS_E_CLASSNOTAVAILABLE;

        var hr = QueryInterface(new StashCommandFactory(), *interfaceId, out var factory);
        *result = factory;
        return hr;
    }

    /// <summary>
    /// この DLL のファイルの絶対パスを返す。
    /// </summary>
    /// <returns>絶対パス。分からなければ <see langword="null"/>。</returns>
    public static string? GetModulePath()
    {
        delegate* unmanaged<int> address = &DllCanUnloadNow;
        if (!NativeMethods.GetModuleHandleExW(
                NativeMethods.GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | NativeMethods.GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                (nint)address,
                out var module))
            return null;

        var buffer = stackalloc char[1024];
        var length = NativeMethods.GetModuleFileNameW(module, buffer, 1024);
        return length is 0 or >= 1024 ? null : new string(buffer, 0, (int)length);
    }

    /// <summary>
    /// DLL を外してよいかどうかを返す。Native AOT の DLL は途中で外せないため、常に断る。
    /// </summary>
    /// <returns>HRESULT。</returns>
    [UnmanagedCallersOnly(EntryPoint = "DllCanUnloadNow")]
    private static int DllCanUnloadNow() => S_FALSE;
}
