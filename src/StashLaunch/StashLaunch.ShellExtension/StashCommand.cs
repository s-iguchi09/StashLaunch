using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューの「StashLaunch に追加」。選んだ項目のパスを、名前付きパイプで本体へ送る。
/// </summary>
[GeneratedComClass]
internal partial class StashCommand : IExplorerCommand
{
    /// <summary>常駐中の本体への接続を待つ長さ。これで繋がらなければ、本体は常駐していないものとして起動する。</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(500);

    /// <summary>起動した本体が待ち受けを始めるまで待つ長さ。初回はデータベースの準備で数秒かかることがある。</summary>
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(20);

    /// <summary>接続した後、送り終えるまで待つ長さ。</summary>
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(3);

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
    /// 項目の状態を返す。本体の設定で隠すことにしていれば隠し、それ以外は有効にする。
    /// </summary>
    /// <remarks>
    /// エクスプローラーはメニューを出すたびに呼ぶので、レジストリの値を 1 つ読むだけにする。
    /// </remarks>
    public int GetState(nint items, int isSlowAllowed, out int state)
    {
        state = IsHidden() ? ECS_HIDDEN : ECS_ENABLED;
        return S_OK;
    }

    /// <summary>
    /// 本体の設定で、項目を隠すことにしているかを返す。値が読めなければ出す。
    /// </summary>
    /// <returns>隠すなら <see langword="true"/>。</returns>
    private static unsafe bool IsHidden()
    {
        uint value = 0;
        var size = (uint)sizeof(uint);
        var result = NativeMethods.RegGetValueW(
            NativeMethods.HKEY_CURRENT_USER, RegisterProtocol.SettingsKeyPath, RegisterProtocol.HiddenValueName,
            NativeMethods.RRF_RT_REG_DWORD, 0, &value, ref size);
        return result == 0 && value != 0;
    }

    /// <summary>EXPCMDSTATE: 有効。</summary>
    private const int ECS_ENABLED = 0;

    /// <summary>EXPCMDSTATE: 隠す。(0x1 は ECS_DISABLED で、押せない状態で表示される)</summary>
    private const int ECS_HIDDEN = 0x2;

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
    /// パスを本体へ送る。本体が常駐していなければ起動してから送る。期限までに送れなければあきらめる。
    /// </summary>
    /// <param name="paths">送るパス。</param>
    /// <returns>送り終えるか、あきらめたら完了するタスク。</returns>
    private static async Task SendAsync(List<string> paths)
    {
        try
        {
            if (paths.Count == 0)
                return;

            var executable = MainProcess.GetExecutablePath();
            if (executable is null)
                return;

            await using var pipe = await ConnectAsync(executable).ConfigureAwait(false);
            if (pipe is null || !MainProcess.IsServer(pipe, executable))
                return;

            using var cancellation = new CancellationTokenSource(WriteTimeout);
            await pipe.WriteAsync(RegisterProtocol.Encode(paths), cancellation.Token).ConfigureAwait(false);
            await pipe.FlushAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 本体が受け取れない場合はあきらめる。エクスプローラーのプロセスを落とさないよう、例外は外へ出さない
        }
    }

    /// <summary>
    /// 本体のパイプに接続する。繋がらなければ本体を起動し、待ち受けを始めるまで待つ。
    /// </summary>
    /// <param name="executable">本体の実行ファイルの絶対パス。</param>
    /// <returns>接続したパイプ。繋がらなければ <see langword="null"/>。</returns>
    private static async Task<NamedPipeClientStream?> ConnectAsync(string executable)
    {
        var pipe = await TryConnectAsync(ConnectTimeout).ConfigureAwait(false);
        if (pipe is not null || !File.Exists(executable) || !MainProcess.Start(executable))
            return pipe;

        return await TryConnectAsync(StartupTimeout).ConfigureAwait(false);
    }

    /// <summary>
    /// 期限まで、本体のパイプへの接続を試す。
    /// </summary>
    /// <param name="timeout">期限。</param>
    /// <returns>接続したパイプ。繋がらなければ <see langword="null"/>。</returns>
    private static async Task<NamedPipeClientStream?> TryConnectAsync(TimeSpan timeout)
    {
        var pipe = new NamedPipeClientStream(".", RegisterProtocol.PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        try
        {
            using var cancellation = new CancellationTokenSource(timeout);
            await pipe.ConnectAsync(cancellation.Token).ConfigureAwait(false);
            return pipe;
        }
        catch (Exception)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            return null;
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
