using Microsoft.Extensions.DependencyInjection;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Tests.Shared;

/// <summary>
/// <see cref="InProcessMediator"/> のテスト。
/// </summary>
public class InProcessMediatorTests
{
    /// <summary>コマンドとクエリが、それぞれのハンドラーに届く。</summary>
    [Fact]
    public async Task 要求が対応するハンドラーに届く()
    {
        using var services = new ServiceCollection()
            .AddMediator(typeof(InProcessMediatorTests).Assembly)
            .BuildServiceProvider();
        var mediator = services.GetRequiredService<IMediator>();

        (await mediator.SendAsync(new DoubleCommand(21))).Should().Be(42);
        (await mediator.SendAsync(new DoubleCommand(4))).Should().Be(8);
        (await mediator.QueryAsync(new LengthQuery("あいう"))).Should().Be(3);
    }

    /// <summary>ハンドラーが無ければ例外になる。</summary>
    [Fact]
    public async Task ハンドラーが無ければ例外になる()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var mediator = new InProcessMediator(services);

        var send = async () => await mediator.SendAsync(new DoubleCommand(1));

        await send.Should().ThrowAsync<InvalidOperationException>();
    }

    /// <summary>値を2倍にする要求。</summary>
    /// <param name="Value">値。</param>
    public sealed record DoubleCommand(int Value) : ICommand<int>;

    /// <summary><see cref="DoubleCommand"/> を処理する。</summary>
    public sealed class DoubleCommandHandler : ICommandHandler<DoubleCommand, int>
    {
        /// <summary>
        /// 値を2倍にして返す。
        /// </summary>
        public ValueTask<int> HandleAsync(DoubleCommand command, CancellationToken cancellationToken) =>
            ValueTask.FromResult(command.Value * 2);
    }

    /// <summary>文字数を取得する要求。</summary>
    /// <param name="Text">文字列。</param>
    public sealed record LengthQuery(string Text) : IQuery<int>;

    /// <summary><see cref="LengthQuery"/> を処理する。</summary>
    public sealed class LengthQueryHandler : IQueryHandler<LengthQuery, int>
    {
        /// <summary>
        /// 文字列の長さを返す。
        /// </summary>
        public ValueTask<int> HandleAsync(LengthQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(query.Text.Length);
    }
}
