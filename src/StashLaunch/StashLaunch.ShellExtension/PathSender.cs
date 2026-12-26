using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューで選んだ項目のパスを読み取り、名前付きパイプで本体へ送る。
/// </summary>
internal static class PathSender
{
    /// <summary>常駐中の本体への接続を待つ長さ。これで繋がらなければ、本体は常駐していないものとして起動する。</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(500);

    /// <summary>起動した本体が待ち受けを始めるまで待つ長さ。初回はデータベースの準備で数秒かかることがある。</summary>
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(20);

    /// <summary>接続した後、送り終えるまで待つ長さ。</summary>
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(3);

    /// <summary>成功。</summary>
    private const int S_OK = 0;

    /// <summary>ファイルシステム上のパスを表す名前の形式。</summary>
    private const uint SIGDN_FILESYSPATH = 0x80058000;

    /// <summary>
    /// 選んだ項目のパスを本体へ送る。送り終わるのを待たずに戻る。
    /// </summary>
    /// <param name="items">選択中の項目(IShellItemArray)。</param>
    /// <param name="tabId">登録先のタブの ID。最初のタブなら <see langword="null"/>。</param>
    /// <returns>HRESULT。</returns>
    public static int Send(nint items, long? tabId)
    {
        try
        {
            // 選択項目は呼び出し元のスレッドでしか読めないので、ここでパスにしておく
            var paths = ReadPaths(items);

            // エクスプローラーの UI スレッドを止めないよう、接続と送信は別のスレッドで行う
            _ = Task.Run(() => SendAsync(tabId, paths));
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
    /// <param name="tabId">登録先のタブの ID。最初のタブなら <see langword="null"/>。</param>
    /// <param name="paths">送るパス。</param>
    /// <returns>送り終えるか、あきらめたら完了するタスク。</returns>
    private static async Task SendAsync(long? tabId, List<string> paths)
    {
        try
        {
            if (paths.Count == 0)
                return;

            var executable = MainProcess.GetExecutablePath();
            if (executable is null)
                return;

            // 本体は 1 回の接続で 1 つだけ受け取るので、分けたときは繋ぎ直す
            foreach (var message in RegisterProtocol.EncodeAll(new RegisterRequest(tabId, paths)))
            {
                await using var pipe = await ConnectAsync(executable).ConfigureAwait(false);
                if (pipe is null || !MainProcess.IsServer(pipe, executable))
                    return;

                using var cancellation = new CancellationTokenSource(WriteTimeout);
                await pipe.WriteAsync(message, cancellation.Token).ConfigureAwait(false);
                await pipe.FlushAsync(cancellation.Token).ConfigureAwait(false);
            }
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
            if (array.GetItemAt(i, out var selected) != S_OK
                || selected.GetDisplayName(SIGDN_FILESYSPATH, out var name) != S_OK)
                continue;

            paths.Add(Marshal.PtrToStringUni(name)!);
            Marshal.FreeCoTaskMem(name);
        }

        return paths;
    }
}
