using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.ContextMenu;
using StashLaunch.ShellExtension;
using System.IO;
using System.IO.Pipes;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューからの受信のテスト。
/// </summary>
public class ContextMenuPipeServiceTests
{
    /// <summary>名前付きパイプで送ったパスを受け取り、知らせる。</summary>
    [Fact]
    public async Task Received_送ったパスを知らせる()
    {
        var name = $"StashLaunch.Tests.{Guid.NewGuid():N}";
        using var service = new ContextMenuPipeService(name, NullLogger<ContextMenuPipeService>.Instance);
        var received = new TaskCompletionSource<RegisterRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = service.Received.Subscribe(request => received.TrySetResult(request));
        await service.StartAsync(CancellationToken.None);
        service.StartAccepting();

        await using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous))
        {
            await pipe.ConnectAsync(5000);
            await pipe.WriteAsync(RegisterProtocol.Encode(new(3, [@"C:\a.txt", @"C:\b"])));
        }

        var request = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        request.TabId.Should().Be(3);
        request.Paths.Should().Equal(@"C:\a.txt", @"C:\b");
        await service.StopAsync(CancellationToken.None);
    }

    /// <summary>受信をやめる途中でも、繋がっている送り手のパスは受け取り終える。</summary>
    [Fact]
    public async Task StopAsync_繋がっている送り手のパスは受け取る()
    {
        var name = $"StashLaunch.Tests.{Guid.NewGuid():N}";
        using var service = new ContextMenuPipeService(name, NullLogger<ContextMenuPipeService>.Instance);
        var received = new List<RegisterRequest>();
        using var subscription = service.Received.Subscribe(received.Add);
        await service.StartAsync(CancellationToken.None);
        service.StartAccepting();
        await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5000);

        // 最初の 1 バイトが読まれるまで待ち、読み取りが始まってから止める
        var message = RegisterProtocol.Encode(new(null, [@"C:\a.txt"]));
        await pipe.WriteAsync(message.AsMemory(0, 1));
        await Task.Run(pipe.WaitForPipeDrain).WaitAsync(TimeSpan.FromSeconds(10));
        var stopping = service.StopAsync(CancellationToken.None);
        await pipe.WriteAsync(message.AsMemory(1));
        await stopping;

        received.Should().ContainSingle().Which.Paths.Should().Equal(@"C:\a.txt");
    }

    /// <summary>壊れたデータや、送らずに切れた接続の後も受け付けを続け、同時に来た 20 件を 1 件も落とさない。</summary>
    [Fact]
    public async Task Received_壊れた接続の後も同時の接続をすべて受け取る()
    {
        var name = $"StashLaunch.Tests.{Guid.NewGuid():N}";
        using var service = new ContextMenuPipeService(name, NullLogger<ContextMenuPipeService>.Instance);
        var received = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var subscription = service.Received.Subscribe(request => received.Add(request.Paths.Single()));
        await service.StartAsync(CancellationToken.None);
        service.StartAccepting();
        async Task SendAsync(byte[] message)
        {
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            await pipe.ConnectAsync(20_000);
            await pipe.WriteAsync(message);
        }

        await SendAsync([]);
        await SendAsync([1, 2]);
        await SendAsync(BitConverter.GetBytes(-1));
        await SendAsync([.. BitConverter.GetBytes(100), 1]);
        var paths = Enumerable.Range(0, 20).Select(i => $@"C:\{i}.txt").ToList();
        await Task.WhenAll(paths.Select(path => SendAsync(RegisterProtocol.Encode(new(null, [path])))));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (received.Count < paths.Count && DateTime.UtcNow < deadline)
            await Task.Delay(20);
        await service.StopAsync(CancellationToken.None);
        received.Should().BeEquivalentTo(paths);
    }

    /// <summary>受け付けを始めるまでは、接続を受け付けない(購読の前に届いたパスを捨てないため)。</summary>
    [Fact]
    public async Task StartAccepting_呼ぶまでは接続を受け付けない()
    {
        var name = $"StashLaunch.Tests.{Guid.NewGuid():N}";
        using var service = new ContextMenuPipeService(name, NullLogger<ContextMenuPipeService>.Instance);
        await service.StartAsync(CancellationToken.None);

        await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        var connect = () => pipe.ConnectAsync(300);

        await connect.Should().ThrowAsync<TimeoutException>();
        await service.StopAsync(CancellationToken.None);
    }

    /// <summary>長さのとおりに届かなかったものは捨てる。</summary>
    [Fact]
    public async Task ReadAsync_途中で切れたものは捨てる()
    {
        using var service = new ContextMenuPipeService("unused", NullLogger<ContextMenuPipeService>.Instance);
        var message = RegisterProtocol.Encode(new(null, [@"C:\a.txt"]));
        using var stream = new MemoryStream(message, 0, message.Length - 1);

        (await service.ReadAsync(stream)).Should().BeNull();
    }

    /// <summary>長さが範囲外のものは、本文を読まずに捨てる。</summary>
    [Fact]
    public async Task ReadAsync_長さが範囲外なら捨てる()
    {
        using var service = new ContextMenuPipeService("unused", NullLogger<ContextMenuPipeService>.Instance);
        using var stream = new MemoryStream(BitConverter.GetBytes(-5));

        (await service.ReadAsync(stream)).Should().BeNull();
    }

    /// <summary>データの置き場所を変えた本体は、右クリックメニューと別の名前で待ち受ける。</summary>
    [Fact]
    public void GetPipeName_置き場所を変えたら別の名前にする()
    {
        using var directory = new TemporaryDirectory();

        ContextMenuPipeService.GetPipeName(new(null)).Should().Be(RegisterProtocol.PipeName);
        ContextMenuPipeService.GetPipeName(new(directory.Path)).Should().StartWith(RegisterProtocol.PipeName + ".").And.NotBe(RegisterProtocol.PipeName);
    }
}
