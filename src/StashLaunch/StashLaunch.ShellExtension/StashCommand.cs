using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューの「StashLaunch に追加」。選んだ項目のパスを、名前付きパイプで本体へ送る。
/// </summary>
[GeneratedComClass]
internal partial class StashCommand : IExplorerCommand
{
    /// <summary>本体が待ち受ける名前付きパイプの名前。</summary>
    private const string PipeName = "StashLaunch.Register";

    /// <summary>本体への接続を待つ長さ(ミリ秒)。</summary>
    private const int ConnectTimeout = 1000;

    /// <summary>成功。</summary>
    private const int S_OK = 0;

    /// <summary>実装していない。</summary>
    private const int E_NOTIMPL = unchecked((int)0x80004001);

    /// <summary>ファイルシステム上のパスを表す名前の形式。</summary>
    private const uint SIGDN_FILESYSPATH = 0x80058000;

    /// <inheritdoc/>
    public int GetTitle(nint items, out nint title)
    {
        title = Marshal.StringToCoTaskMemUni("StashLaunch に追加");
        return S_OK;
    }

    /// <inheritdoc/>
    public int GetIcon(nint items, out nint icon)
    {
        icon = Marshal.StringToCoTaskMemUni(@"%SystemRoot%\System32\imageres.dll,-5");
        return S_OK;
    }

    /// <inheritdoc/>
    public int GetToolTip(nint items, out nint toolTip)
    {
        toolTip = 0;
        return E_NOTIMPL;
    }

    /// <inheritdoc/>
    public int GetCanonicalName(out Guid name)
    {
        name = DllExports.CommandClassId;
        return S_OK;
    }

    /// <inheritdoc/>
    public int GetState(nint items, int isSlowAllowed, out int state)
    {
        state = 0; // 常に有効
        return S_OK;
    }

    /// <inheritdoc/>
    public int GetFlags(out int flags)
    {
        flags = 0; // 子を持たない普通の項目
        return S_OK;
    }

    /// <inheritdoc/>
    public int EnumSubCommands(out nint commands)
    {
        commands = 0;
        return E_NOTIMPL;
    }

    /// <inheritdoc/>
    public int Invoke(nint items, nint bindContext)
    {
        try
        {
            var paths = ReadPaths(items);
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(ConnectTimeout);
            pipe.Write(Encoding.UTF8.GetBytes(string.Join('\n', paths)));
            return S_OK;
        }
        catch (Exception ex)
        {
            // 例外をエクスプローラー側へ漏らさない
            return ex.HResult;
        }
    }

    /// <summary>
    /// 選択中の項目のパスを読み取る。ごみ箱など、パスの無い項目は飛ばす。
    /// </summary>
    /// <param name="items">選択中の項目(IShellItemArray)。</param>
    /// <returns>パスの一覧。</returns>
    private static unsafe List<string> ReadPaths(nint items)
    {
        var paths = new List<string>();
        if (items == 0)
            return paths;

        var array = ComInterfaceMarshaller<IShellItemArray>.ConvertToManaged((void*)items)!;
        if (array.GetCount(out var count) != S_OK)
            return paths;

        for (uint i = 0; i < count; i++)
        {
            if (array.GetItemAt(i, out var item) != S_OK
                || item.GetDisplayName(SIGDN_FILESYSPATH, out var name) != S_OK)
                continue;

            paths.Add(Marshal.PtrToStringUni(name)!);
            Marshal.FreeCoTaskMem(name);
        }

        return paths;
    }
}
