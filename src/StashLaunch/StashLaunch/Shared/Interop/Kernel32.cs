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
    /// 今のプロセスのパッケージの名前を返す。
    /// </summary>
    /// <param name="length">名前を入れる場所の長さ。戻ったときは要る長さ。</param>
    /// <param name="packageFullName">名前を入れる場所。</param>
    /// <returns>エラーの番号。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? packageFullName);
}
