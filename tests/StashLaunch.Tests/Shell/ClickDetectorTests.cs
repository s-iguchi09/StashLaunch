using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="ClickDetector"/> のテスト。
/// </summary>
public class ClickDetectorTests
{
    /// <summary>1 回のクリックで知らせるもの。</summary>
    private readonly ClickDetector _single = new(count: 1, maxGap: 0, tolerance: 8);

    /// <summary>ダブルクリックで知らせるもの。</summary>
    private readonly ClickDetector _double = new(count: 2, maxGap: 500, tolerance: 4);

    /// <summary>クリックするたびに知らせる。</summary>
    [Fact]
    public void Release_1回のクリックで知らせる()
    {
        Click(_single, 1000).Should().BeTrue();
        Click(_single, 1100).Should().BeTrue();
    }

    /// <summary>ドラッグ、長押し、途中でほかのボタンを押したものは数えない。</summary>
    [Fact]
    public void Release_クリックでなければ知らせない()
    {
        _single.Press(1000, 100, 100);
        _single.Release(1100, 120, 100).Should().BeFalse();
        _single.Press(2000, 100, 100);
        _single.Release(2600, 100, 100).Should().BeFalse();
        _single.Press(3000, 100, 100);
        _single.Cancel();
        _single.Release(3050, 100, 100).Should().BeFalse();
    }

    /// <summary>途中で離れたら、押した位置に戻って放しても知らせない。少しの動きなら知らせる。</summary>
    [Theory]
    [InlineData(120, false)]
    [InlineData(105, true)]
    public void Release_途中で離れたら知らせない(int movedTo, bool expected)
    {
        _single.Press(1000, 100, 100);
        _single.IsPressed.Should().BeTrue();
        _single.Move(movedTo, 100);
        _single.Move(100, 100);

        _single.Release(1200, 100, 100).Should().Be(expected);
        _single.IsPressed.Should().BeFalse();
    }

    /// <summary>ダブルクリックで 1 度だけ知らせ、続けた 3 回目では知らせない。</summary>
    [Fact]
    public void Release_ダブルクリックで1度だけ知らせる()
    {
        Click(_double, 1000).Should().BeFalse();
        Click(_double, 1200).Should().BeTrue();
        Click(_double, 1400).Should().BeFalse();
    }

    /// <summary>間が空いたか離れた場所のクリックは、1 回目として数え直す。</summary>
    [Fact]
    public void Release_続いていなければ数え直す()
    {
        Click(_double, 1000).Should().BeFalse();
        Click(_double, 1600).Should().BeFalse();
        Click(_double, 1700, x: 110).Should().BeFalse();
        Click(_double, 1800, x: 110).Should().BeTrue();
    }

    /// <summary>2 回目がドラッグなら知らせず、次のクリックは 1 回目になる。</summary>
    [Fact]
    public void Release_2回目がドラッグなら知らせない()
    {
        Click(_double, 1000).Should().BeFalse();
        _double.Press(1200, 100, 100);
        _double.Release(1300, 200, 100).Should().BeFalse();
        Click(_double, 1400).Should().BeFalse();
    }

    /// <summary>
    /// 50 ミリ秒だけ押す。
    /// </summary>
    /// <param name="detector">試すもの。</param>
    /// <param name="time">押す時刻。</param>
    /// <param name="x">カーソルの横の位置。</param>
    /// <returns>知らせたかどうか。</returns>
    private static bool Click(ClickDetector detector, int time, int x = 100)
    {
        detector.Press(time, x, 100);
        return detector.Release(time + 50, x, 100);
    }
}
