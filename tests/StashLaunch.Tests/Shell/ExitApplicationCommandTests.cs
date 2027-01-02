using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// 終了の手順のテスト。
/// </summary>
public class ExitApplicationCommandTests
{
    /// <summary>ウィンドウを隠し、受け付けをやめ、保存を待ってから終了する。</summary>
    [Fact]
    public async Task Handle_受け付けをやめて保存を待ってから終了する()
    {
        var steps = new List<string>();

        await CreateHandler(steps).HandleAsync(new(), default);

        steps.Should().Equal("隠す", "受け付けをやめる", "待つ", "終了");
    }

    /// <summary>受け付けをやめ終えるまで保存を待ち始めず、保存が終わるまで終了しない。</summary>
    [Fact]
    public async Task Handle_前の手順が終わるまで次へ進まない()
    {
        var steps = new List<string>();
        var stopped = new TaskCompletionSource();
        var saved = new TaskCompletionSource<bool>();
        var shell = new FakeShell(steps, failing: null) { Stopped = stopped.Task };
        var handler = new ExitApplicationCommandHandler(
            shell,
            shell,
            _ =>
            {
                shell.Record("待つ");
                return saved.Task;
            },
            () => steps.Add("終了"),
            NullLogger<ExitApplicationCommandHandler>.Instance);

        var exiting = handler.HandleAsync(new(), default).AsTask();
        steps.Should().Equal("隠す", "受け付けをやめる");

        stopped.SetResult();
        steps.Should().Equal("隠す", "受け付けをやめる", "待つ");

        saved.SetResult(true);
        await exiting;
        steps.Should().Equal("隠す", "受け付けをやめる", "待つ", "終了");
    }

    /// <summary>途中の手順に失敗しても、残りの手順を行って終了する。</summary>
    /// <param name="failing">失敗させる手順。</param>
    [Theory]
    [InlineData("隠す")]
    [InlineData("受け付けをやめる")]
    [InlineData("待つ")]
    public async Task Handle_途中で失敗しても保存を待って終了する(string failing)
    {
        var steps = new List<string>();

        await CreateHandler(steps, failing).HandleAsync(new(), default);

        steps.Should().Equal("隠す", "受け付けをやめる", "待つ", "終了");
    }

    /// <summary>
    /// 手順を記録するハンドラーを作る。
    /// </summary>
    /// <param name="steps">記録する先。</param>
    /// <param name="failing">失敗させる手順。省くと、どれも成功する。</param>
    /// <returns>ハンドラー。</returns>
    private static ExitApplicationCommandHandler CreateHandler(List<string> steps, string? failing = null)
    {
        var shell = new FakeShell(steps, failing);
        return new(
            shell,
            shell,
            _ =>
            {
                shell.Record("待つ");
                return Task.FromResult(true);
            },
            () => steps.Add("終了"),
            NullLogger<ExitApplicationCommandHandler>.Instance);
    }

    /// <summary>
    /// 呼ばれた手順を記録するだけの、ウィンドウと入り口。
    /// </summary>
    /// <param name="steps">記録する先。</param>
    /// <param name="failing">失敗させる手順。</param>
    private sealed class FakeShell(List<string> steps, string? failing) : IShellIntake, ILauncherWindow
    {
        /// <summary>受け付けをやめ終えたら完了するタスク。</summary>
        public Task Stopped { get; init; } = Task.CompletedTask;

        /// <summary>利用者から見えているかどうか。</summary>
        public bool IsOpen => true;

        /// <summary>何もしない。</summary>
        /// <param name="method">呼び出した方法。</param>
        public void Open(SummonMethod method = SummonMethod.Direct)
        {
        }

        /// <summary>隠したことを記録する。</summary>
        public void Close() => Record("隠す");

        /// <summary>受け付けをやめたことを記録する。</summary>
        /// <returns><see cref="Stopped"/> のタスク。</returns>
        public Task StopAcceptingAsync()
        {
            Record("受け付けをやめる");
            return Stopped;
        }

        /// <summary>
        /// 手順を記録し、失敗させる手順なら例外を投げる。
        /// </summary>
        /// <param name="step">手順。</param>
        public void Record(string step)
        {
            steps.Add(step);
            if (step == failing)
                throw new InvalidOperationException(step);
        }
    }
}
