using StashLaunch.Shared;
using System.Diagnostics;

namespace StashLaunch.Tests.Shared;

/// <summary>
/// <see cref="StaWorker"/> のテスト。
/// </summary>
public class StaWorkerTests
{
    /// <summary>頼んだ処理を、同じ STA のスレッドで、頼んだ順に行う。</summary>
    [Fact]
    public async Task RunAsync_同じSTAのスレッドで順に行う()
    {
        using var worker = new StaWorker("Test");
        var order = new List<int>();

        var threads = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => worker.RunAsync(() =>
        {
            order.Add(i);
            return (Thread.CurrentThread.ManagedThreadId, State: Thread.CurrentThread.GetApartmentState());
        })));

        order.Should().Equal(Enumerable.Range(0, 100));
        threads.Distinct().Should().ContainSingle().Which.State.Should().Be(ApartmentState.STA);
    }

    /// <summary>処理が例外を投げたら頼んだ側へそのまま伝え、次の処理は続ける。</summary>
    [Fact]
    public async Task RunAsync_例外を伝えて次の処理を続ける()
    {
        using var worker = new StaWorker("Test");

        var failing = () => worker.RunAsync<int>(() => throw new InvalidOperationException("原因"));

        (await failing.Should().ThrowAsync<InvalidOperationException>()).WithMessage("原因");
        (await worker.RunAsync(() => 1)).Should().Be(1);
    }

    /// <summary>破棄の前に頼まれた処理は終えてから止まり、破棄の後に頼まれた処理は取り消す。</summary>
    [Fact]
    public async Task Dispose_頼まれた処理を終えてから止まる()
    {
        var worker = new StaWorker("Test");
        using var gate = new ManualResetEventSlim();
        var first = worker.RunAsync(() => { gate.Wait(); return 1; });
        var second = worker.RunAsync(() => 2);

        var disposing = Task.Run(worker.Dispose);
        await Task.Delay(50);
        gate.Set();
        await disposing;
        var late = worker.RunAsync(() => 3);

        first.IsCompletedSuccessfully.Should().BeTrue();
        second.IsCompletedSuccessfully.Should().BeTrue();
        late.IsCanceled.Should().BeTrue();
    }

    /// <summary>2 回破棄しても例外を出さない。</summary>
    [Fact]
    public void Dispose_二回呼んでもよい()
    {
        var worker = new StaWorker("Test");
        worker.Dispose();

        worker.Invoking(w => w.Dispose()).Should().NotThrow();
    }

    /// <summary>終わらない処理があっても、破棄はいつまでも待たない。</summary>
    [Fact]
    public async Task Dispose_終わらない処理を待ち続けない()
    {
        var worker = new StaWorker("Test");
        using var gate = new ManualResetEventSlim();
        var stuck = worker.RunAsync(() => { gate.Wait(); return 1; });
        var watch = Stopwatch.StartNew();

        await Task.Run(worker.Dispose);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        gate.Set();
        (await stuck.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(1);
    }
}
