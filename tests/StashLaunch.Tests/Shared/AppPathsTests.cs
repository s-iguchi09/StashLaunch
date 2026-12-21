using StashLaunch.Shared;
using System.IO;

namespace StashLaunch.Tests.Shared;

/// <summary>
/// <see cref="AppPaths"/> のテスト。
/// </summary>
public class AppPathsTests
{
    /// <summary>既定ではローミングの AppData に置く。</summary>
    [Fact]
    public void 既定の置き場所はローミングのAppData()
    {
        var paths = new AppPaths(null);

        paths.DataDirectory.Should().Be(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StashLaunch"));
        paths.InstanceName.Should().Be("StashLaunch");
    }

    /// <summary>置き場所を差し替えると、別のアプリとして扱う。</summary>
    [Fact]
    public void 置き場所を差し替えると多重起動の名前も変わる()
    {
        var paths = new AppPaths(@"C:\temp\a");

        paths.SettingsFile.Should().Be(@"C:\temp\a\settings.json");
        paths.InstanceName.Should().NotBe("StashLaunch")
            .And.Be(new AppPaths(@"c:\TEMP\a").InstanceName)
            .And.NotBe(new AppPaths(@"C:\temp\b").InstanceName);
    }

    /// <summary>既定の置き場所を指定しても、指定しないときと同じアプリとして扱う。</summary>
    [Fact]
    public void 既定の置き場所を指定しても多重起動の名前は同じ()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StashLaunch");

        new AppPaths(directory.ToUpperInvariant() + Path.DirectorySeparatorChar).InstanceName.Should().Be("StashLaunch");
    }
}
