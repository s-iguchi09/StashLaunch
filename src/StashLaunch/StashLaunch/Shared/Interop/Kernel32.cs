using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// プロセスの情報を調べる Windows の機能。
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
