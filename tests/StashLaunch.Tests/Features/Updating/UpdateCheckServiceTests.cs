using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.Updating;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Tests.Features.Updating;

/// <summary>
/// <see cref="UpdateCheckService"/> のテスト。
/// </summary>
public class UpdateCheckServiceTests
{
    /// <summary>決めた長さだけ待ってから 1 回だけ確かめ、失敗しても本体を止めない。</summary>
    /// <param name="fails">確かめるのに失敗するかどうか。</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 待ってから一度だけ確かめる(bool fails)
    {
        var time = new SkippingTime();
        var mediator = new FakeMediator { Failure = fails ? new InvalidOperationException("通信の失敗") : null };
        using var service = new UpdateCheckService(mediator, time, NullLogger<UpdateCheckService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));

        time.Delays.Should().Equal(UpdateCheckService.Delay);
        mediator.Sent.Should().ContainSingle().Which.Should().BeOfType<PrepareUpdateCommand>();
    }

    /// <summary>待っている間に終了したら、確かめずにすぐ止まる。</summary>
    [Fact]
    public async Task 待っている間に終了したら確かめない()
    {
        var mediator = new FakeMediator();
        using var service = new UpdateCheckService(mediator, TimeProvider.System, NullLogger<UpdateCheckService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        mediator.Sent.Should().BeEmpty();
        service.ExecuteTask!.IsFaulted.Should().BeFalse();
    }

    /// <summary>
    /// 待つ長さを記録し、すぐに待ち終える時計。
    /// </summary>
    private sealed class SkippingTime : TimeProvider
    {
        /// <summary>頼まれた待つ長さ。</summary>
        public List<TimeSpan> Delays { get; } = [];

        /// <summary>
        /// 長さを記録し、すぐに動くタイマーを返す。
        /// </summary>
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);
            return System.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    /// <summary>
    /// 送られた要求を記録する送り先。
    /// </summary>
    private sealed class FakeMediator : IMediator
    {
        /// <summary>送られた要求。</summary>
        public List<object> Sent { get; } = [];

        /// <summary>投げる例外。無ければ <see langword="null"/>。</summary>
        public Exception? Failure { get; init; }

        /// <summary>
        /// 要求を記録する。
        /// </summary>
        public ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            Sent.Add(command);
            return Failure is null ? new(default(TResult)!) : throw Failure;
        }

        /// <summary>
        /// 使わない。
        /// </summary>
        public ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
