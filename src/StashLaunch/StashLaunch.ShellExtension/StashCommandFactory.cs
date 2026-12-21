using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// <see cref="StashCommand"/> を作る工場。
/// </summary>
[GeneratedComClass]
internal partial class StashCommandFactory : IClassFactory
{
    /// <summary>集約に対応していない。</summary>
    private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);

    /// <summary>
    /// 右クリックメニューの項目を作る。
    /// </summary>
    public int CreateInstance(nint outer, in Guid interfaceId, out nint instance)
    {
        instance = 0;
        return outer != 0
            ? CLASS_E_NOAGGREGATION
            : DllExports.QueryInterface(new StashCommand(), interfaceId, out instance);
    }

    /// <summary>
    /// DLL を読み込んだままにする要求を受ける。何もしない。
    /// </summary>
    public int LockServer(int isLocked) => 0;
}
