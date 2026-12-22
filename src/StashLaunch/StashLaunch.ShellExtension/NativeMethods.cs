using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューの DLL が呼ぶ Windows の関数。
/// </summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>GetModuleHandleExW: 渡したアドレスを含むモジュールを探す。</summary>
    public const uint GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS = 0x4;

    /// <summary>GetModuleHandleExW: モジュールの参照の数を増やさない。</summary>
    public const uint GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT = 0x2;

    /// <summary>OpenProcess: 実行ファイルの名前など、限られた情報だけを読む権利。</summary>
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>CreateProcessW: 拡張した起動情報(STARTUPINFOEXW)を渡す。</summary>
    public const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;

    /// <summary>CreateProcessW: 親のコンソールを引き継がない。</summary>
    public const uint DETACHED_PROCESS = 0x00000008;

    /// <summary>プロセスの属性: パッケージのアプリの環境で、子プロセスをどう作るかの方針。</summary>
    public const nint PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY = 0x00020012;

    /// <summary>
    /// PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY の値: 作るプロセスが起動する子プロセスを、パッケージのアプリの環境の外で動かす。
    /// </summary>
    /// <remarks>
    /// 名前の似た OVERRIDE(0x04)は、作るプロセスを環境の<b>中</b>で動かす値なので使わない。
    /// </remarks>
    public const uint PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE = 0x01;

    /// <summary>レジストリの HKEY_CURRENT_USER。</summary>
    public static readonly nint HKEY_CURRENT_USER = unchecked((nint)(int)0x80000001);

    /// <summary>RegGetValueW: REG_DWORD の値だけを読む。</summary>
    public const uint RRF_RT_REG_DWORD = 0x00000010;

    /// <summary>
    /// レジストリの値を読む。
    /// </summary>
    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegGetValueW(nint key, string subKey, string valueName, uint flags, nint type, void* data, ref uint size);

    /// <summary>
    /// アドレスを含むモジュールのハンドルを返す。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetModuleHandleExW(uint flags, nint address, out nint module);

    /// <summary>
    /// モジュールのファイルのパスを返す。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial uint GetModuleFileNameW(nint module, char* fileName, uint size);

    /// <summary>
    /// 名前付きパイプの待ち受け側のプロセス ID を返す。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    /// <summary>
    /// プロセスを開く。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    /// <summary>
    /// プロセスの実行ファイルの絶対パスを返す。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QueryFullProcessImageNameW(nint process, uint flags, char* name, ref uint size);

    /// <summary>
    /// ハンドルを閉じる。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    /// <summary>
    /// プロセスの属性の一覧を初期化する。<paramref name="list"/> が 0 なら、要る大きさを返す。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InitializeProcThreadAttributeList(nint list, int count, uint flags, ref nint size);

    /// <summary>
    /// プロセスの属性の一覧に、属性を 1 つ設定する。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, void* value, nuint size, nint previousValue, nint returnSize);

    /// <summary>
    /// プロセスの属性の一覧を片付ける。
    /// </summary>
    [LibraryImport("kernel32.dll")]
    public static partial void DeleteProcThreadAttributeList(nint list);

    /// <summary>
    /// プロセスを作る。
    /// </summary>
    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CreateProcessW(
        string? applicationName,
        char* commandLine,
        nint processAttributes,
        nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        nint environment,
        string? currentDirectory,
        StartupInfoEx* startupInfo,
        ProcessInformation* processInformation);

    /// <summary>
    /// 拡張した起動情報(STARTUPINFOEXW)。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInfoEx
    {
        /// <summary>構造体の大きさ。</summary>
        public int Size;

        /// <summary>予約。</summary>
        public nint Reserved;

        /// <summary>デスクトップの名前。</summary>
        public nint Desktop;

        /// <summary>窓の見出し。</summary>
        public nint Title;

        /// <summary>窓の横の位置。</summary>
        public int X;

        /// <summary>窓の縦の位置。</summary>
        public int Y;

        /// <summary>窓の幅。</summary>
        public int XSize;

        /// <summary>窓の高さ。</summary>
        public int YSize;

        /// <summary>コンソールの幅(文字数)。</summary>
        public int XCountChars;

        /// <summary>コンソールの高さ(文字数)。</summary>
        public int YCountChars;

        /// <summary>コンソールの色。</summary>
        public int FillAttribute;

        /// <summary>有効にする項目。</summary>
        public int Flags;

        /// <summary>窓の出し方。</summary>
        public short ShowWindow;

        /// <summary>予約。</summary>
        public short Reserved2Size;

        /// <summary>予約。</summary>
        public nint Reserved2;

        /// <summary>標準入力。</summary>
        public nint StdInput;

        /// <summary>標準出力。</summary>
        public nint StdOutput;

        /// <summary>標準エラー。</summary>
        public nint StdError;

        /// <summary>プロセスの属性の一覧。</summary>
        public nint AttributeList;
    }

    /// <summary>
    /// 作ったプロセスとスレッドの情報(PROCESS_INFORMATION)。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        /// <summary>プロセスのハンドル。</summary>
        public nint Process;

        /// <summary>スレッドのハンドル。</summary>
        public nint Thread;

        /// <summary>プロセス ID。</summary>
        public uint ProcessId;

        /// <summary>スレッド ID。</summary>
        public uint ThreadId;
    }
}
