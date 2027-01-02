using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 本体(StashLaunch.exe)のプロセスを調べたり、起動したりする。
/// </summary>
internal static unsafe class MainProcess
{
    /// <summary>本体の実行ファイルの名前。この DLL と同じフォルダに置く。</summary>
    private const string ExecutableName = "StashLaunch.exe";

    /// <summary>
    /// 本体の実行ファイルの絶対パスを返す。この DLL と同じフォルダにあるものとする。
    /// </summary>
    /// <returns>実行ファイルの絶対パス。DLL の場所が分からなければ <see langword="null"/>。</returns>
    public static string? GetExecutablePath()
    {
        var module = DllExports.GetModulePath();
        var directory = module is null ? null : Path.GetDirectoryName(module);
        return directory is null ? null : Path.Combine(directory, ExecutableName);
    }

    /// <summary>
    /// パイプの待ち受け側が、この DLL と同じフォルダの本体かを調べる。
    /// </summary>
    /// <remarks>
    /// <see cref="PipeOptions.CurrentUserOnly"/> は別のユーザーへの送信を防ぐだけなので、同じユーザーのほかのプロセスが
    /// 同じ名前で待ち受けていても接続できてしまう。パスを渡す前に、相手の実行ファイルを確かめる。
    /// </remarks>
    /// <param name="pipe">接続したパイプ。</param>
    /// <param name="expectedPath">本体の実行ファイルの絶対パス。</param>
    /// <returns>本体なら <see langword="true"/>。</returns>
    public static bool IsServer(NamedPipeClientStream pipe, string expectedPath)
    {
        if (!NativeMethods.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var processId))
            return false;

        var process = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == 0)
            return false;

        try
        {
            var buffer = stackalloc char[1024];
            uint size = 1024;
            if (!NativeMethods.QueryFullProcessImageNameW(process, 0, buffer, ref size))
                return false;

            var actual = new string(buffer, 0, (int)size);
            return string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            NativeMethods.CloseHandle(process);
        }
    }

    /// <summary>
    /// 本体を、ウィンドウを開かずに常駐だけ始めるよう起動する。
    /// </summary>
    /// <remarks>
    /// パッケージで登録したとき、右クリックメニューの DLL は COM の代理プロセスで動く(従来の登録では、エクスプローラーの中で動く)。代理プロセスから起動した本体は、親を指定しても
    /// パッケージの環境に入る(実機で確認)。本体には「子プロセスを環境の外で作る」方針を付けて起動し、
    /// 本体のほうで自分を起動し直して外へ出る。
    /// </remarks>
    /// <param name="path">本体の実行ファイルの絶対パス。</param>
    /// <returns>起動できたら <see langword="true"/>。</returns>
    public static bool Start(string path)
    {
        // 属性を付けられなければ、付けずに起動する
        return TryCreate(path, withPolicy: true) || TryCreate(path, withPolicy: false);
    }

    /// <summary>
    /// プロセスを作る。
    /// </summary>
    /// <param name="path">実行ファイルの絶対パス。</param>
    /// <param name="withPolicy">子プロセスを環境の外で作る方針を付けるかどうか。</param>
    /// <returns>作れたら <see langword="true"/>。</returns>
    private static bool TryCreate(string path, bool withPolicy)
    {
        nint size = 0;
        nint list = 0;
        try
        {
            var flags = NativeMethods.DETACHED_PROCESS;
            if (withPolicy)
            {
                NativeMethods.InitializeProcThreadAttributeList(0, 1, 0, ref size);
                list = Marshal.AllocHGlobal(size);
                if (!NativeMethods.InitializeProcThreadAttributeList(list, 1, 0, ref size))
                {
                    Marshal.FreeHGlobal(list);
                    list = 0;
                    return false;
                }

                // 名前の似た OVERRIDE(0x04)は、作るプロセスを環境の中で動かす値なので使わない
                var policy = NativeMethods.PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE;
                if (!NativeMethods.UpdateProcThreadAttribute(list, 0, NativeMethods.PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY, &policy, sizeof(uint), 0, 0))
                    return false;

                flags |= NativeMethods.EXTENDED_STARTUPINFO_PRESENT;
                return Create(path, flags, list);
            }

            return Create(path, flags, 0);
        }
        finally
        {
            if (list != 0)
            {
                NativeMethods.DeleteProcThreadAttributeList(list);
                Marshal.FreeHGlobal(list);
            }
        }
    }

    /// <summary>
    /// CreateProcessW を呼ぶ。
    /// </summary>
    /// <param name="path">実行ファイルの絶対パス。</param>
    /// <param name="flags">作るときのフラグ。</param>
    /// <param name="list">属性の一覧。なければ 0。</param>
    /// <returns>作れたら <see langword="true"/>。</returns>
    private static bool Create(string path, uint flags, nint list)
    {
        var startup = new NativeMethods.StartupInfoEx
        {
            Size = list != 0 ? sizeof(NativeMethods.StartupInfoEx) : Marshal.OffsetOf<NativeMethods.StartupInfoEx>(nameof(NativeMethods.StartupInfoEx.AttributeList)).ToInt32(),
            AttributeList = list,
        };
        NativeMethods.ProcessInformation information;

        // CreateProcessW はコマンドラインを書き換えることがあるので、書き込める場所に置く
        var commandLine = $"\"{path}\" {RegisterProtocol.BackgroundArgument}\0".ToCharArray();
        fixed (char* text = commandLine)
        {
            if (!NativeMethods.CreateProcessW(path, text, 0, 0, false, flags, 0, Path.GetDirectoryName(path), &startup, &information))
                return false;
        }

        NativeMethods.CloseHandle(information.Thread);
        NativeMethods.CloseHandle(information.Process);
        return true;
    }
}
