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

    /// <inheritdoc/>
    public int CreateInstance(nint outer, in Guid interfaceId, out nint instance)
    {
        instance = 0;
        return outer != 0
            ? CLASS_E_NOAGGREGATION
            : DllExports.QueryInterface(new StashCommand(), interfaceId, out instance);
    }

    /// <inheritdoc/>
    public int LockServer(int isLocked) => 0;
}
