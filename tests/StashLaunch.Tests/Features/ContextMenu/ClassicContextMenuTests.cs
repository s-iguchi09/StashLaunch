using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using StashLaunch.Features.ContextMenu;
using System.IO;
using System.Runtime.InteropServices;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// <see cref="ClassicContextMenu"/> のテスト。本物のレジストリには書かず、一時的なファイルに作ったレジストリを使う。
/// </summary>
public sealed class ClassicContextMenuTests : IDisposable
{
    /// <summary>読み書きできる権限。</summary>
    private const int KEY_ALL_ACCESS = 0xF003F;

    /// <summary>レジストリのファイルを置くフォルダ。</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("StashLaunchTests");

    /// <summary>ファイルに作ったレジストリ。</summary>
    private readonly RegistryKey _root;

    /// <summary>
    /// 一時的なファイルにレジストリを作る。
    /// </summary>
    public ClassicContextMenuTests()
    {
        RegLoadAppKeyW(Path.Combine(_directory.FullName, "test.hiv"), out var handle, KEY_ALL_ACCESS, 0, 0).Should().Be(0);
        _root = RegistryKey.FromHandle(handle);
    }

    /// <summary>登録すると登録済みになり、外すとキーが残らない。</summary>
    [Fact]
    public void Register_登録して外せる()
    {
        var menu = new ClassicContextMenu(_directory.FullName, _root);

        menu.Register();
        menu.IsRegistered().Should().BeTrue();
        menu.IsOrphaned().Should().BeFalse();

        menu.Unregister();
        menu.IsRegistered().Should().BeFalse();
        using var verb = _root.OpenSubKey(@"Software\Classes\AllFilesystemObjects\shell\StashLaunch");
        using var server = _root.OpenSubKey(@"Software\Classes\CLSID\" + ClassicContextMenu.ClassId);
        verb.Should().BeNull();
        server.Should().BeNull();
    }

    /// <summary>まだあるほかのフォルダの登録は、外さない。</summary>
    [Fact]
    public void Unregister_ほかのフォルダの登録は残す()
    {
        var other = new ClassicContextMenu(_directory.FullName, _root);
        other.Register();
        var menu = new ClassicContextMenu(AppContext.BaseDirectory, _root);

        menu.Unregister();

        menu.IsRegisteredElsewhere().Should().BeTrue();
        other.IsRegistered().Should().BeTrue();
    }

    /// <summary>どのフォルダの登録でも外すときは、まだあるほかのフォルダの登録も外す。</summary>
    [Fact]
    public void Remove_ほかのフォルダの登録も外す()
    {
        var other = new ClassicContextMenu(_directory.FullName, _root);
        other.Register();

        new ClassicContextMenu(AppContext.BaseDirectory, _root).Remove();

        other.IsRegistered().Should().BeFalse();
    }

    /// <summary>フォルダが無くなった登録は、無くなったとみなして外す。</summary>
    [Fact]
    public void Unregister_フォルダが無くなった登録は外す()
    {
        var gone = new ClassicContextMenu(Path.Combine(_directory.FullName, "無い"), _root);
        gone.Register();
        var menu = new ClassicContextMenu(AppContext.BaseDirectory, _root);
        menu.IsOrphaned().Should().BeTrue();

        menu.Unregister();

        gone.IsRegistered().Should().BeFalse();
    }

    /// <summary>
    /// レジストリを閉じ、ファイルを消す。
    /// </summary>
    public void Dispose()
    {
        _root.Dispose();
        _directory.Delete(recursive: true);
    }

    /// <summary>ファイルのレジストリを、このプロセスだけに読み込む。無ければ作る。</summary>
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegLoadAppKeyW(string file, out SafeRegistryHandle key, int access, int options, int reserved);
}
