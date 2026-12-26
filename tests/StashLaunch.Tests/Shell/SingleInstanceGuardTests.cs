using StashLaunch.Shared;
using StashLaunch.Shell;
using System.Security.AccessControl;
using System.Security.Principal;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="SingleInstanceGuard"/> のテスト。
/// </summary>
public class SingleInstanceGuardTests
{
    /// <summary>管理者として起動した本体のように、目印を開く権限が無いときも、例外を出さずに2つ目として断る。</summary>
    [Fact]
    public void TryAcquire_目印を開く権限が無ければ断る()
    {
        var paths = new AppPaths($@"C:\StashLaunch.Tests\{Guid.NewGuid()}");
        var security = new MutexSecurity();
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), MutexRights.FullControl, AccessControlType.Allow));
        using var other = MutexAcl.Create(false, $@"Local\{paths.InstanceName}", out _, security);

        SingleInstanceGuard.TryAcquire(paths).Should().BeNull();
        SingleInstanceGuard.IsRunning(paths).Should().BeTrue();
    }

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

    /// <summary>1つ目が終わりかけていて頼めなければ、終わるのを待って1つ目になる。</summary>
    [Fact]
    public async Task AcquireOrNotify_終わるのを待って目印を取る()
    {
        var paths = new AppPaths($@"C:\StashLaunch.Tests\{Guid.NewGuid()}");
        var first = SingleInstanceGuard.TryAcquire(paths)!;

        var waiting = Task.Run(() => SingleInstanceGuard.AcquireOrNotify(paths, requestsShow: true));
        await Task.Delay(200);
        waiting.IsCompleted.Should().BeFalse();
        first.Dispose();

        using var next = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        next.Should().NotBeNull();
    }
}
