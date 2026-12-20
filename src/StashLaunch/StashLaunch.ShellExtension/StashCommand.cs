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

    /// <summary>本体への接続と送信を待つ長さ。</summary>
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(3);

    /// <summary>成功。</summary>
    private const int S_OK = 0;

    /// <summary>実装していない。</summary>
    private const int E_NOTIMPL = unchecked((int)0x80004001);

    /// <summary>ファイルシステム上のパスを表す名前の形式。</summary>
    private const uint SIGDN_FILESYSPATH = 0x80058000;

    /// <summary>
    /// メニューに出す項目名を返す。
    /// </summary>
    public int GetTitle(nint items, out nint title)
    {
        title = Marshal.StringToCoTaskMemUni("StashLaunch に追加");
        return S_OK;
    }

    /// <summary>
    /// 項目のアイコンを返す。アイコンは出さない。
    /// </summary>
    public int GetIcon(nint items, out nint icon)
    {
        icon = Marshal.StringToCoTaskMemUni(@"%SystemRoot%\System32\imageres.dll,-5");
        return S_OK;
    }

    /// <summary>
    /// 項目の説明を返す。説明は出さない。
    /// </summary>
    public int GetToolTip(nint items, out nint toolTip)
    {
        toolTip = 0;
        return E_NOTIMPL;
    }

    /// <summary>
    /// 項目を識別する GUID を返す。
    /// </summary>
    public int GetCanonicalName(out Guid name)
    {
        name = DllExports.CommandClassId;
        return S_OK;
    }

    /// <summary>
    /// 項目の状態を返す。常に有効にする。
    /// </summary>
    public int GetState(nint items, int isSlowAllowed, out int state)
    {
        state = 0; // 常に有効
        return S_OK;
    }

    /// <summary>
    /// 項目の種類を返す。
    /// </summary>
    public int GetFlags(out int flags)
    {
        flags = 0; // 子を持たない普通の項目
        return S_OK;
    }

    /// <summary>
    /// 子のメニューを返す。子のメニューは持たない。
    /// </summary>
    public int EnumSubCommands(out nint commands)
    {
        commands = 0;
        return E_NOTIMPL;
    }

    /// <summary>
    /// 選んだ項目のパスを本体へ送る。
    /// </summary>
    public int Invoke(nint items, nint bindContext)
    {
        try
        {
            // 選択項目は呼び出し元のスレッドでしか読めないので、ここでパスにしておく
            var paths = ReadPaths(items);

            // エクスプローラーの UI スレッドを止めないよう、接続と送信は別のスレッドで行う
            _ = Task.Run(() => SendAsync(paths));
            return S_OK;
        }
        catch (Exception ex)
        {
            // 例外をエクスプローラー側へ漏らさない
            return ex.HResult;
        }
    }

    /// <summary>
    /// パスを本体へ送る。期限までに送れなければあきらめる。
    /// </summary>
    /// <param name="paths">送るパス。</param>
    /// <returns>送り終えるか、あきらめたら完了するタスク。</returns>
    private static async Task SendAsync(List<string> paths)
    {
        try
        {
            using var cancellation = new CancellationTokenSource(SendTimeout);
            await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            await pipe.ConnectAsync(cancellation.Token).ConfigureAwait(false);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(string.Join('\n', paths)), cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 本体が受け取れない場合はあきらめる。エクスプローラーのプロセスを落とさないよう、例外は外へ出さない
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
