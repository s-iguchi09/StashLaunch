using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// ウィンドウの表示を切り替えるコマンドのテスト。
/// </summary>
public class LauncherCommandTests
{
    /// <summary>出ていれば隠し、出ていなければ、呼び出した方法を添えて出す。</summary>
    [Theory]
    [InlineData(true, "Close")]
    [InlineData(false, "Open DoubleTap")]
    public async Task Toggle_出ていれば隠し出ていなければ出す(bool isOpen, string expected)
    {
        var window = new FakeWindow { IsOpen = isOpen };

        await new ToggleLauncherCommandHandler(window).HandleAsync(new(SummonMethod.DoubleTap), CancellationToken.None);

        window.Calls.Should().Equal(expected);
    }

    /// <summary>出すコマンドは、もう出ていても隠さない。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Show_出ていても隠さない(bool isOpen)
    {
        var window = new FakeWindow { IsOpen = isOpen };

        await new ShowLauncherCommandHandler(window).HandleAsync(new(SummonMethod.Mouse), CancellationToken.None);

        window.Calls.Should().Equal("Open Mouse");
    }

    /// <summary>
    /// 呼ばれたことを記録するウィンドウ。
    /// </summary>
    private sealed class FakeWindow : ILauncherWindow
    {
        /// <summary>呼ばれた順の記録。</summary>
        public List<string> Calls { get; } = [];

        /// <summary>利用者から見えているかどうか。</summary>
        public bool IsOpen { get; init; }

        /// <summary>出したことを記録する。</summary>
        /// <param name="method">呼び出した方法。</param>
        public void Open(SummonMethod method = SummonMethod.Direct) => Calls.Add($"Open {method}");

        /// <summary>隠したことを記録する。</summary>
        public void Close() => Calls.Add("Close");
    }
}
