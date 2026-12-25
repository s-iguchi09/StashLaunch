using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.IO;
using System.Runtime.InteropServices;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 一時的なファイルに作ったレジストリ。本物のレジストリに書かずに試すために使う。
/// </summary>
internal sealed class TemporaryRegistry : IDisposable
{
    /// <summary>読み書きできる権限。</summary>
    private const int KEY_ALL_ACCESS = 0xF003F;

    /// <summary>
    /// 一時的なフォルダを作り、その中のファイルにレジストリを作る。
    /// </summary>
    public TemporaryRegistry()
    {
        RegLoadAppKeyW(Path.Combine(Directory.FullName, "test.hiv"), out var handle, KEY_ALL_ACCESS, 0, 0).Should().Be(0);
        Root = RegistryKey.FromHandle(handle);
    }

    /// <summary>レジストリのファイルを置いた、一時的なフォルダ。</summary>
    public DirectoryInfo Directory { get; } = System.IO.Directory.CreateTempSubdirectory("StashLaunchTests");

    /// <summary>いちばん上のキー。</summary>
    public RegistryKey Root { get; }

    /// <summary>
    /// レジストリを閉じ、フォルダを消す。
    /// </summary>
    public void Dispose()
    {
        Root.Dispose();
        Directory.Delete(recursive: true);
    }

    /// <summary>ファイルのレジストリを、このプロセスだけに読み込む。無ければ作る。</summary>
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegLoadAppKeyW(string file, out SafeRegistryHandle key, int access, int options, int reserved);
}
