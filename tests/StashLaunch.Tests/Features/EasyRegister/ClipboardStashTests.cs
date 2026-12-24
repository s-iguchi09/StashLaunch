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

    /// <summary>窓を出すとボタンが出て、登録するとボタンが消える。検索欄に文字がある間と、窓を隠した後は出さない。</summary>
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
        await WaitUntilAsync(() => viewModel.Board.IsIdle);
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Select(item => item.Target).Should().Equal(a);
    }

    /// <summary>調べている間に窓を隠したら、後から届いた結果でボタンを出さない。</summary>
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
    /// 条件が満たされるまで待つ。10 秒で打ち切る。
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
