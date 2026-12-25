using StashLaunch.Shared;
using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="SingleInstanceGuard"/> のテスト。
/// </summary>
public class SingleInstanceGuardTests
{
    /// <summary>起動中は2つ目を断り、終わったらまた起動できる。</summary>
    [Fact]
    public void TryAcquire_起動中だけ2つ目を断る()
    {
        var paths = new AppPaths($@"C:\StashLaunch.Tests\{Guid.NewGuid()}");

        using (var first = SingleInstanceGuard.TryAcquire(paths))
        {
            first.Should().NotBeNull();
            SingleInstanceGuard.TryAcquire(paths).Should().BeNull();
        }

        using var next = SingleInstanceGuard.TryAcquire(paths);
        next.Should().NotBeNull();
    }

    /// <summary>終了の途中で目印だけを手放すと、次の起動が1つ目になれる。</summary>
    [Fact]
    public void Release_次の起動が1つ目になれる()
    {
        var paths = new AppPaths($@"C:\StashLaunch.Tests\{Guid.NewGuid()}");
        using var first = SingleInstanceGuard.TryAcquire(paths);

        first!.Release();

        using var next = SingleInstanceGuard.TryAcquire(paths);
        next.Should().NotBeNull();
    }
}
