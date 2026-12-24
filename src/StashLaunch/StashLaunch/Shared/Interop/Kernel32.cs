using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// プロセスとドライブの情報を調べる Windows の機能。
/// </summary>
internal static class Kernel32
{
    /// <summary>GetCurrentPackageFullName: パッケージの環境で動いていない。</summary>
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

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
    /// <c>subst</c> でフォルダを割り当てたドライブの、割り当て先を返す。割り当て先へは接続しない。
    /// </summary>
    /// <param name="drive">ドライブ(<c>C:</c> の形)。</param>
    /// <returns>割り当て先(<c>C:\folder</c> か <c>UNC\server\share</c> の形)。フォルダを割り当てたものでなければ <see langword="null"/>。</returns>
    public static string? GetSubstTarget(string drive)
    {
        var buffer = new char[32 * 1024];
        var length = QueryDosDevice(drive, buffer, (uint)buffer.Length);
        var target = new string(buffer, 0, (int)length).Split('\0')[0];
        return target.StartsWith(@"\??\", StringComparison.Ordinal) ? target[4..] : null;
    }

    /// <summary>
    /// MS-DOS のデバイス名の、割り当て先を返す。
    /// </summary>
    /// <param name="deviceName">デバイス名。</param>
    /// <param name="targetPath">割り当て先を入れる場所。</param>
    /// <param name="max">場所の長さ。</param>
    /// <returns>入れた長さ。失敗したら 0。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, [Out] char[] targetPath, uint max);

    /// <summary>
    /// 今のプロセスのパッケージの名前を返す。
    /// </summary>
    /// <param name="length">名前を入れる場所の長さ。戻ったときは要る長さ。</param>
    /// <param name="packageFullName">名前を入れる場所。</param>
    /// <returns>エラーの番号。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? packageFullName);
}
