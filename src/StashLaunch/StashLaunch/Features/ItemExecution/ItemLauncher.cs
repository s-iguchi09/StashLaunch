using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace StashLaunch.Features.ItemExecution;

/// <summary>
/// ファイル、フォルダ、URL を、Windows に関連付けられたアプリで開く。
/// </summary>
public interface IItemLauncher
{
    /// <summary>
    /// 対象を開く。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <exception cref="Win32Exception">開けなかったとき。</exception>
    void Launch(string target);
}

/// <summary>
/// エクスプローラーと同じ方法(ShellExecute)で開く <see cref="IItemLauncher"/>。
/// </summary>
public sealed class ShellItemLauncher : IItemLauncher
{
    /// <summary>
    /// 対象を開く。ファイルは、そのファイルのあるフォルダを作業フォルダにする。
    /// </summary>
    public void Launch(string target)
    {
        var startInfo = new ProcessStartInfo(target) { UseShellExecute = true };
        if (File.Exists(target))
            startInfo.WorkingDirectory = Path.GetDirectoryName(target);

        // 開いたアプリのプロセスは追わないので、すぐ手放す
        using var process = Process.Start(startInfo);
    }
}
