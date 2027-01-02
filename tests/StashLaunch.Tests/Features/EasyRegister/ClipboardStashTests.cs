using R3;
using StashLaunch.Features.EasyRegister;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;
using StashLaunch.Shell;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Features.EasyRegister;

/// <summary>
/// コピーした項目を調べてから登録するまでのテスト。
/// </summary>
public class ClipboardStashTests
{
    /// <summary>どのタブかに登録済みのものは除く。パスは大文字と小文字を区別しない。</summary>
    [Fact]
    public async Task Detect_登録済みのものを除く()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var tab = await context.Mediator.SendAsync(new AddTabCommand("案件"));
        await context.Mediator.SendAsync(new StashItemsCommand(tab.Id, [a, "https://example.com/"], 0));
        var handler = new DetectClipboardQueryHandler(new FakeClipboard([a.ToUpperInvariant(), b, "https://example.com/"]), context.Database);

        (await handler.HandleAsync(new DetectClipboardQuery(), default)).Should().Equal(b);
    }

    /// <summary>ドラッグで違う書き方のまま登録したものも、登録済みとして除く。</summary>
    [Fact]
    public async Task Detect_書き方の違う登録済みのものを除く()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var folder = Environment.SystemDirectory;
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [a.Replace('\\', '/'), folder + @"\"], 0));
        var handler = new DetectClipboardQueryHandler(new FakeClipboard([a, folder]), context.Database);

        (await handler.HandleAsync(new DetectClipboardQuery(), default)).Should().BeEmpty();
    }

    /// <summary>ウィンドウを開いたときは、ファイルに触れずに消えたものも返す。登録を選んだときに、あるかを確かめて除く。</summary>
    [Fact]
    public async Task Detect_登録を選んだときだけあるかを確かめる()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        string[] targets = [a, a + ".消した", "https://example.com/"];
        var handler = new DetectClipboardQueryHandler(new FakeClipboard(targets), context.Database);

        (await handler.HandleAsync(new DetectClipboardQuery(), default)).Should().Equal(targets);
        (await handler.HandleAsync(new DetectClipboardQuery(ForStash: true), default)).Should().Equal(a, "https://example.com/");
    }

    /// <summary>「~」を含むパスは、書かれたまま返し、登録した後は登録済みとして除く。</summary>
    [Fact]
    public async Task Detect_短い名前の形のものも登録したら除く()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("LONGFO~1.txt");
        var handler = new DetectClipboardQueryHandler(new FakeClipboard([a]), context.Database);

        var stashed = await handler.HandleAsync(new DetectClipboardQuery(ForStash: true), default);
        stashed.Should().Equal(a);
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, stashed, 0));

        (await handler.HandleAsync(new DetectClipboardQuery(), default)).Should().BeEmpty();
    }

    /// <summary>消えたものだけのときは、押すと案内を出し、何も登録しない。</summary>
    [Fact]
    public async Task StashCommand_消えたものだけなら案内を出す()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        context.Clipboard.Targets = [context.CreateFile("a.txt") + ".消した"];
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();
        await viewModel.Board.LoadAsync();
        viewModel.Clipboard.Detect();
        await WaitUntilAsync(() => viewModel.Clipboard.IsVisible.Value);

        viewModel.Clipboard.StashCommand.Execute(Unit.Default);
        await WaitUntilAsync(() => viewModel.Board.Message.Value.Length > 0 && viewModel.Board.IsIdle);

        viewModel.Board.Message.Value.Should().Contain("登録できるファイル");
        (await context.TargetsAsync()).Should().BeEmpty();
    }

    /// <summary>ウィンドウを開くとボタンが出て、登録するとボタンが消える。検索欄に文字がある間と、ウィンドウを隠した後は出さない。</summary>
    [Fact]
    public async Task StashCommand_登録してボタンを消す()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        context.Clipboard.Targets = [a];
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();
        await viewModel.Board.LoadAsync();
        var clipboard = viewModel.Clipboard;

        clipboard.Detect();
        await WaitUntilAsync(() => clipboard.IsVisible.Value);
        clipboard.Description.Value.Should().Contain(a);
        viewModel.SearchText.Value = "文字";
        clipboard.IsVisible.Value.Should().BeFalse();
        clipboard.StashCommand.CanExecute().Should().BeFalse();
        viewModel.SearchText.Value = string.Empty;
        clipboard.IsVisible.Value.Should().BeTrue();

        clipboard.StashCommand.Execute(Unit.Default);
        clipboard.IsVisible.Value.Should().BeFalse();
        await WaitUntilAsync(() => viewModel.Board.Message.Value.Length > 0 && viewModel.Board.IsIdle);
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Select(item => item.Target).Should().Equal(a);
    }

    /// <summary>登録するものを読んでいる間にタブを変えても、選んだときのタブに登録する。自動のタブを開いているときは、最初の手動のタブに登録する。</summary>
    [Fact]
    public async Task StashCommand_選んだときのタブに登録する()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        var second = await context.Mediator.SendAsync(new AddTabCommand("2"));
        var (a, b) = (context.CreateFile("a.txt"), context.CreateFile("b.txt"));
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();
        await viewModel.Board.LoadAsync();

        await StashFromAsync(tab => tab.Id == second.Id, a, tab => tab.Id == StashDatabase.DefaultTabId);
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(second.Id))).Select(item => item.Target).Should().Equal(a);

        await StashFromAsync(tab => tab.Kind == TabKind.Recent, b, tab => tab.Id == second.Id);
        (await context.TargetsAsync()).Should().Equal(b);

        // 開いているタブで登録を選び、読み終わる前にほかのタブへ切り替える
        async Task StashFromAsync(Func<TabViewModel, bool> opened, string target, Func<TabViewModel, bool> next)
        {
            await SelectAsync(opened);
            context.Clipboard.Targets = [target];
            viewModel.Clipboard.Detect();
            await WaitUntilAsync(() => viewModel.Clipboard.IsVisible.Value);

            var gate = new TaskCompletionSource();
            context.Clipboard.Gate = gate.Task;
            viewModel.Board.Message.Value = string.Empty;
            viewModel.Clipboard.StashCommand.Execute(Unit.Default);
            context.Clipboard.Gate = Task.CompletedTask;
            await SelectAsync(next);
            gate.SetResult();
            await WaitUntilAsync(() => viewModel.Board.Message.Value.Length > 0 && viewModel.Board.IsIdle);
        }

        // タブを切り替え、読み込みが終わるまで待つ
        async Task SelectAsync(Func<TabViewModel, bool> isTarget)
        {
            viewModel.Board.SelectTabCommand.Execute(viewModel.Board.Tabs.Single(isTarget));
            await WaitUntilAsync(() => isTarget(viewModel.Board.CurrentTab.Value) && viewModel.Board.IsIdle);
        }
    }

    /// <summary>調べた後に別のものをコピーしたら、登録するときに読み直し、今コピーされているものを登録する。</summary>
    [Fact]
    public async Task StashCommand_今コピーされているものを登録する()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        var b = context.CreateFile("b.txt");
        context.Clipboard.Targets = [context.CreateFile("a.txt")];
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();
        await viewModel.Board.LoadAsync();
        viewModel.Clipboard.Detect();
        await WaitUntilAsync(() => viewModel.Clipboard.IsVisible.Value);

        context.Clipboard.Targets = [b, b + ".消した"];
        viewModel.Clipboard.StashCommand.Execute(Unit.Default);
        viewModel.Reset();
        await WaitUntilAsync(() => viewModel.Board.Message.Value.Length > 0 && viewModel.Board.IsIdle);

        (await context.TargetsAsync()).Should().Equal(b);
        viewModel.Clipboard.IsVisible.Value.Should().BeFalse();
    }

    /// <summary>登録に時間がかかっている間に別のものをコピーしてウィンドウを開き直しても、そのボタンを消さず、続けて登録できる。</summary>
    [Fact]
    public async Task StashCommand_前の登録を待つ間にも登録できる()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        var (a, b, c) = (context.CreateFile("a.txt"), context.CreateFile("b.txt"), context.CreateFile("c.txt"));
        using var viewModel = new MainWindowViewModel(context.Mediator);
        var clipboard = viewModel.Clipboard;
        await Task.Yield();
        await viewModel.Board.LoadAsync();
        context.Clipboard.Targets = [a];
        clipboard.Detect();
        await WaitUntilAsync(() => clipboard.IsVisible.Value);

        var (first, second) = (new TaskCompletionSource(), new TaskCompletionSource());
        context.Clipboard.Gate = first.Task;
        clipboard.StashCommand.Execute(Unit.Default);
        viewModel.Reset();
        context.Clipboard.Targets = [b];
        context.Clipboard.Gate = Task.CompletedTask;
        clipboard.Detect();
        await WaitUntilAsync(() => clipboard.IsVisible.Value);

        first.SetResult();
        await WaitUntilAsync(() => viewModel.Board.Message.Value.Length > 0 && viewModel.Board.IsIdle);
        clipboard.IsVisible.Value.Should().BeTrue("後からコピーしたものは、まだ登録していないため");

        // 前の登録が終わっていなくても、次の登録を始められる
        context.Clipboard.Gate = second.Task;
        clipboard.StashCommand.Execute(Unit.Default);
        context.Clipboard.Targets = [c];
        context.Clipboard.Gate = Task.CompletedTask;
        clipboard.Detect();
        await WaitUntilAsync(() => clipboard.IsVisible.Value);
        clipboard.StashCommand.Execute(Unit.Default);
        await WaitUntilAsync(() => viewModel.Board.Tiles.Any(tile => tile.Item?.Target == c));
        second.SetResult();
        await WaitUntilAsync(() => viewModel.Board.Tiles.Any(tile => tile.Item?.Target == b));

        (await context.TargetsAsync()).Should().Equal(a, c, b);
    }

    /// <summary>ボタンのほかの方法で登録したらボタンを消し、外したらまた出す。ウィンドウを隠した後は調べない。</summary>
    [Fact]
    public async Task Refresh_ほかの方法での登録に合わせる()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        context.Clipboard.Targets = [a];
        using var viewModel = new MainWindowViewModel(context.Mediator);
        var clipboard = viewModel.Clipboard;
        await Task.Yield();
        await viewModel.Board.LoadAsync();
        clipboard.Detect();
        await WaitUntilAsync(() => clipboard.IsVisible.Value);

        viewModel.Board.BeginStashToCurrentTab()([a]);
        await WaitUntilAsync(() => !clipboard.IsVisible.Value);
        viewModel.Board.UnstashCommand.Execute(viewModel.Board.Tiles[0]);
        await WaitUntilAsync(() => clipboard.IsVisible.Value);

        var reads = context.Clipboard.ReadCount;
        viewModel.Reset();
        await WaitUntilAsync(() => viewModel.Board.IsIdle);
        viewModel.Board.BeginStashToCurrentTab()([a]);
        await WaitUntilAsync(() => viewModel.Board.IsIdle);
        context.Clipboard.ReadCount.Should().Be(reads);
    }

    /// <summary>ウィンドウを開いている間に設定を変えたら、すぐにボタンを消すか、調べて出す。同じ値なら調べ直さず、ウィンドウを隠している間も調べない。</summary>
    [Fact]
    public async Task IsEnabled_変えたらすぐに合わせる()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        context.Clipboard.Targets = [context.CreateFile("a.txt")];
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();
        viewModel.Clipboard.Detect();
        await WaitUntilAsync(() => viewModel.Clipboard.IsVisible.Value);

        viewModel.Clipboard.IsEnabled = false;

        viewModel.Clipboard.IsVisible.Value.Should().BeFalse();

        viewModel.Clipboard.IsEnabled = true;
        await WaitUntilAsync(() => viewModel.Clipboard.IsVisible.Value);

        var reads = context.Clipboard.ReadCount;
        viewModel.Clipboard.IsEnabled = true;
        viewModel.Reset();
        viewModel.Clipboard.IsEnabled = false;
        viewModel.Clipboard.IsEnabled = true;
        await WaitUntilAsync(() => viewModel.Board.IsIdle);
        context.Clipboard.ReadCount.Should().Be(reads);
    }

    /// <summary>順番を待つ間に中断されたら、クリップボードを読まずに終わる。</summary>
    [Fact]
    public async Task ReadTargetsAsync_中断されていれば読まない()
    {
        using var reader = new ClipboardReader(Microsoft.Extensions.Logging.Abstractions.NullLogger<ClipboardReader>.Instance);

        (await reader.ReadTargetsAsync(new CancellationToken(canceled: true))).Should().BeEmpty();
    }

    /// <summary>調べている間にウィンドウを隠したら、後から届いた結果でボタンを出さない。次にウィンドウを開いたときは、また調べる。</summary>
    [Fact]
    public async Task Reset_調べている途中の結果を使わない()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var context = new StashTestContext();
        var gate = new TaskCompletionSource();
        context.Clipboard.Targets = [context.CreateFile("a.txt")];
        context.Clipboard.Gate = gate.Task;
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();

        viewModel.Clipboard.Detect();
        viewModel.Reset();
        gate.SetResult();
        await Task.Delay(100);

        context.Clipboard.ReadCount.Should().Be(1);
        viewModel.Clipboard.IsVisible.Value.Should().BeFalse();

        viewModel.Clipboard.Detect();
        await WaitUntilAsync(() => viewModel.Clipboard.IsVisible.Value);
    }

    /// <summary>設定で止めているときは、クリップボードを読まない。</summary>
    [Fact]
    public async Task Detect_設定で止めていれば読まない()
    {
        using var context = new StashTestContext();
        context.Clipboard.Targets = [context.CreateFile("a.txt")];
        using var viewModel = new MainWindowViewModel(context.Mediator);
        viewModel.Clipboard.IsEnabled = false;

        viewModel.Clipboard.Detect();
        await Task.Delay(50);

        context.Clipboard.ReadCount.Should().Be(0);
        viewModel.Clipboard.IsVisible.Value.Should().BeFalse();
    }

    /// <summary>
    /// 条件が満たされるまで待つ。10秒で打ち切る。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <returns>待ち終わり。</returns>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }
    }
}
