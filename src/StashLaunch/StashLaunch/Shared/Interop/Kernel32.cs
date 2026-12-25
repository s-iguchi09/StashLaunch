using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// プロセスの情報を調べる Windows の機能。
/// </summary>
internal static class Kernel32
{
    /// <summary>GetCurrentPackageFullName: パッケージの環境で動いていない。</summary>
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    /// <summary>OpenProcess: 実行ファイルの場所など、限られた情報だけを読む。</summary>
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>実行ファイルの場所を受け取る長さ。Windows のパスの上限。</summary>
    private const int MaxPathLength = 32768;

    /// <summary>
    /// 今のプロセスが、パッケージの環境で動いているかを調べる。
    /// </summary>
    /// <returns>パッケージの環境で動いていれば <see langword="true"/>。</returns>
    public static bool HasPackageIdentity()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != APPMODEL_ERROR_NO_PACKAGE;
    }

    /// <summary>
    /// プロセスの実行ファイルの場所を調べる。起動の途中のプロセスでも読める。
    /// </summary>
    /// <param name="processId">プロセスの番号。</param>
    /// <returns>実行ファイルの絶対パス。終了しているときや、読めないときは <see langword="null"/>。</returns>
    public static string? GetProcessPath(int processId)
    {
        using var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process.IsInvalid)
            return null;

        var path = new char[MaxPathLength];
        var length = path.Length;
        return QueryFullProcessImageNameW(process, 0, path, ref length) ? new string(path, 0, length) : null;
    }

    /// <summary>
    /// プロセスを開く。
    /// </summary>
    /// <param name="desiredAccess">行いたい操作。</param>
    /// <param name="inheritHandle">子のプロセスに引き継ぐかどうか。</param>
    /// <param name="processId">プロセスの番号。</param>
    /// <returns>プロセスのハンドル。開けなければ無効なハンドル。</returns>
    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    /// <summary>
    /// プロセスの実行ファイルの場所を返す。
    /// </summary>
    /// <param name="process">プロセスのハンドル。</param>
    /// <param name="flags">パスの書き方。0 なら普通のパス。</param>
    /// <param name="path">パスを受け取る領域。</param>
    /// <param name="length">受け取る領域の長さ。戻ったときは入れた長さ。</param>
    /// <returns>読めたら <see langword="true"/>。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, [Out] char[] path, ref int length);

    /// <summary>
    /// ドライブの割り当て先を調べる。割り当て先には問い合わせない。
    /// </summary>
    /// <param name="drive">ドライブの名前(「C:」の形)。</param>
    /// <returns>割り当て先のデバイスの名前。割り当てが無ければ <see langword="null"/>。</returns>
    public static string? GetDriveTarget(string drive)
    {
        // 長いパスの割り当ても入る長さにする。戻った中身は、割り当て先が複数あれば 0 で区切られていて、先頭が今のもの
        var buffer = new char[33000];
        return QueryDosDeviceW(drive, buffer, buffer.Length) == 0 ? null : new string(buffer, 0, Array.IndexOf(buffer, '\0'));
    }

    /// <summary>
    /// MS-DOS のデバイスの名前の割り当て先を返す。
    /// </summary>
    /// <param name="deviceName">デバイスの名前。</param>
    /// <param name="targetPath">割り当て先を入れる場所。</param>
    /// <param name="length">場所の長さ。</param>
    /// <returns>入れた文字数。失敗すれば 0。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int QueryDosDeviceW(string deviceName, [Out] char[] targetPath, int length);

    /// <summary>
    /// 今のプロセスのパッケージの名前を返す。
    /// </summary>
    /// <param name="length">名前を入れる場所の長さ。戻ったときは要る長さ。</param>
    /// <param name="packageFullName">名前を入れる場所。</param>
    /// <returns>エラーの番号。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? packageFullName);
}
