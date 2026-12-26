using Microsoft.Extensions.DependencyInjection;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Tests.Shared;

/// <summary>
/// 本体の要求とハンドラーの対応と、<see cref="InProcessMediator"/> の異常系のテスト。
/// </summary>
public class MediatorRegistrationTests
{
    /// <summary>本体のどの要求にも、ハンドラーがちょうど 1 つある。書き忘れは、使うまで気付けないため。</summary>
    [Fact]
    public void 本体の要求にはハンドラーが1つずつある()
    {
        var assembly = typeof(StashDatabase).Assembly;
        var services = new ServiceCollection();
        services.AddMediator(assembly);
        var needed = assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false })
            .SelectMany(type => type.GetInterfaces().Where(i => i.IsGenericType).Select(i => (type, i)))
            .Select(pair => pair.i.GetGenericTypeDefinition() == typeof(ICommand<>) ? typeof(ICommandHandler<,>).MakeGenericType(pair.type, pair.i.GenericTypeArguments[0])
                : pair.i.GetGenericTypeDefinition() == typeof(IQuery<>) ? typeof(IQueryHandler<,>).MakeGenericType(pair.type, pair.i.GenericTypeArguments[0])
                : null)
            .OfType<Type>()
            .ToList();

        needed.Should().NotBeEmpty();
        needed.Where(handler => services.Count(service => service.ServiceType == handler) != 1).Should().BeEmpty();
    }

    /// <summary>ハンドラーの例外と取り消しの通知は、包まずにそのまま伝わる。</summary>
    [Fact]
    public async Task 例外と取り消しの通知をそのまま伝える()
    {
        var mediator = Create();
        using var cancellation = new CancellationTokenSource();

        var failing = async () => await mediator.SendAsync(new Double(-1), cancellation.Token);

        (await failing.Should().ThrowExactlyAsync<ArgumentOutOfRangeException>()).Which.Data["token"].Should().Be(cancellation.Token);
    }

    /// <summary>初めての要求が同時に届いても、すべて正しく処理する。</summary>
    [Fact]
    public async Task 初めての要求が同時に届いても処理する()
    {
        var mediator = Create();

        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(i => Task.Run(() => mediator.SendAsync(new Double(i)).AsTask())));

        results.Should().Equal(Enumerable.Range(0, 32).Select(i => i * 2));
    }

    /// <summary>
    /// このテストのハンドラーをつないだ送り先を作る。
    /// </summary>
    /// <returns>送り先。</returns>
    private static IMediator Create()
    {
        var services = new ServiceCollection();
        services.AddTransient<ICommandHandler<Double, int>, DoubleHandler>();
        return new InProcessMediator(services.BuildServiceProvider());
    }

    /// <summary>
    /// 2 倍にする要求。
    /// </summary>
    /// <param name="Value">値。</param>
    private sealed record Double(int Value) : ICommand<int>;

    /// <summary>
    /// <see cref="Double"/> を処理する。
    /// </summary>
    private sealed class DoubleHandler : ICommandHandler<Double, int>
    {
        /// <summary>
        /// 2 倍にする。負の値なら、受け取った通知を添えて例外を投げる。
        /// </summary>
        public ValueTask<int> HandleAsync(Double command, CancellationToken cancellationToken) =>
            command.Value >= 0 ? new(command.Value * 2) : throw new ArgumentOutOfRangeException(nameof(command)) { Data = { ["token"] = cancellationToken } };
    }
}
