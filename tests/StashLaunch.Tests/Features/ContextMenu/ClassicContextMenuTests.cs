using StashLaunch.Features.ContextMenu;
using System.IO;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// <see cref="ClassicContextMenu"/> のテスト。本物のレジストリには書かず、一時的なファイルに作ったレジストリを使う。
/// </summary>
public sealed class ClassicContextMenuTests : IDisposable
{
    /// <summary>登録を書くレジストリ。</summary>
    private readonly TemporaryRegistry _registry = new();

    /// <summary>登録すると登録済みになり、外すとキーが残らない。</summary>
    [Fact]
    public void Register_登録して外せる()
    {
        var menu = new ClassicContextMenu(_registry.Directory.FullName, _registry.Root);

        menu.Register();
        menu.IsRegistered().Should().BeTrue();
        menu.IsOrphaned().Should().BeFalse();

        menu.Unregister();
        menu.IsRegistered().Should().BeFalse();
        using var verb = _registry.Root.OpenSubKey(@"Software\Classes\AllFilesystemObjects\shell\StashLaunch");
        using var server = _registry.Root.OpenSubKey(@"Software\Classes\CLSID\" + ClassicContextMenu.ClassId);
        verb.Should().BeNull();
        server.Should().BeNull();
    }

    /// <summary>まだあるほかのフォルダの登録は、外さない。</summary>
    [Fact]
    public void Unregister_ほかのフォルダの登録は残す()
    {
        var other = new ClassicContextMenu(_registry.Directory.FullName, _registry.Root);
        other.Register();
        var menu = new ClassicContextMenu(AppContext.BaseDirectory, _registry.Root);

        menu.Unregister();

        menu.IsRegisteredElsewhere().Should().BeTrue();
        other.IsRegistered().Should().BeTrue();
    }

    /// <summary>どのフォルダの登録でも外すときは、まだあるほかのフォルダの登録も外す。</summary>
    [Fact]
    public void Remove_ほかのフォルダの登録も外す()
    {
        var other = new ClassicContextMenu(_registry.Directory.FullName, _registry.Root);
        other.Register();

        new ClassicContextMenu(AppContext.BaseDirectory, _registry.Root).Remove();

        other.IsRegistered().Should().BeFalse();
    }

    /// <summary>フォルダが無くなった登録は、無くなったとみなして外す。</summary>
    [Fact]
    public void Unregister_フォルダが無くなった登録は外す()
    {
        var gone = new ClassicContextMenu(Path.Combine(_registry.Directory.FullName, "存在しない"), _registry.Root);
        gone.Register();
        var menu = new ClassicContextMenu(AppContext.BaseDirectory, _registry.Root);
        menu.IsOrphaned().Should().BeTrue();

        menu.Unregister();

        gone.IsRegistered().Should().BeFalse();
    }

    /// <summary>項目のキーを作ったところで止まった登録は、登録済みとみなさない。</summary>
    [Fact]
    public void IsRegistered_途中で止まった登録は数えない()
    {
        var menu = new ClassicContextMenu(_registry.Directory.FullName, _registry.Root);
        menu.Register();
        using (var verb = _registry.Root.OpenSubKey(@"Software\Classes\AllFilesystemObjects\shell\StashLaunch", writable: true))
            verb!.DeleteValue("ExplorerCommandHandler");

        menu.IsRegistered().Should().BeFalse();
    }

    /// <summary>クラスの ID が、パッケージのマニフェストに書いたものと同じ。</summary>
    [Fact]
    public void ClassId_マニフェストと同じ() =>
        File.ReadAllText(FindManifest()).Should().Contain($"Id=\"{ClassicContextMenu.ClassId.Trim('{', '}')}\"");

    /// <summary>
    /// ソースのマニフェストを探す。
    /// </summary>
    /// <returns>マニフェストのパス。</returns>
    private static string FindManifest()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, ManifestPath)))
            directory = directory.Parent;
        return Path.Combine(directory.FullName, ManifestPath);
    }

    /// <summary>リポジトリの中の、マニフェストの場所。</summary>
    private const string ManifestPath = @"src\StashLaunch\StashLaunch.ShellExtension\Package\AppxManifest.xml";

    /// <summary>
    /// レジストリを片付ける。
    /// </summary>
    public void Dispose() => _registry.Dispose();
}
