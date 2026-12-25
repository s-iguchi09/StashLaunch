using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="DoubleTapDetector"/> のテスト。
/// </summary>
public class DoubleTapDetectorTests
{
    /// <summary>試すもの。</summary>
    private readonly DoubleTapDetector _detector = new();

    /// <summary>続けて 2 回押すと 1 度だけ知らせ、3 回目は次の 1 回目として数える。</summary>
    [Fact]
    public void Release_続けて2回押したら知らせる()
    {
        Tap(1000).Should().BeFalse();
        Tap(1200).Should().BeTrue();
        Tap(1400).Should().BeFalse();
        Tap(1600).Should().BeTrue();
    }

    /// <summary>時刻が桁あふれしても数えられる。</summary>
    [Fact]
    public void Release_時刻が桁あふれしても数える()
    {
        Tap(int.MaxValue - 80).Should().BeFalse();
        Tap(unchecked(int.MaxValue + 100)).Should().BeTrue();
    }

    /// <summary>ほかのキーなどを押している間の 1 回は数えない。</summary>
    [Fact]
    public void Release_ほかに押しているものがあれば数えない()
    {
        _detector.Press(1000, isAlone: false);
        _detector.Release(1050).Should().BeFalse();
        Tap(1200).Should().BeFalse();
        _detector.Press(1400, isAlone: false);
        _detector.Release(1450).Should().BeFalse();
    }

    /// <summary>時刻の差が符号付きの範囲を超えるほど間が空いても、続けて押したとみなさない。</summary>
    [Fact]
    public void Release_とても長く空いたら数え直す()
    {
        Tap(1000).Should().BeFalse();
        Tap(unchecked(1050 + int.MinValue)).Should().BeFalse();
    }

    /// <summary>押したまま初めの状態に戻すと、次の押し下げから数える。</summary>
    [Fact]
    public void Reset_押していたことも忘れる()
    {
        _detector.Press(1000);
        _detector.Reset();

        Tap(5000).Should().BeFalse();
        Tap(5200).Should().BeTrue();
    }

    /// <summary>間が空いたら、後のほうを 1 回目として数え直す。</summary>
    [Fact]
    public void Release_間が空いたら数え直す()
    {
        Tap(1000).Should().BeFalse();
        Tap(1400).Should().BeFalse();
        Tap(1600).Should().BeTrue();
    }

    /// <summary>押したままにしたものは数えない。押している間に続けて届く通知は無視する。</summary>
    [Fact]
    public void Release_長押しは数えない()
    {
        Tap(1000).Should().BeFalse();
        for (var time = 1200; time <= 1700; time += 50)
            _detector.Press(time);
        _detector.Release(1720).Should().BeFalse();
        Tap(1800).Should().BeFalse();
    }

    /// <summary>Ctrl+C を続けたときや、間にほかの操作が入ったときは知らせない。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Release_ほかの操作が入ったら知らせない(bool whilePressed)
    {
        for (var time = 1000; time <= 1400; time += 200)
        {
            _detector.Press(time);
            if (whilePressed)
                _detector.Cancel();
            _detector.Release(time + 50).Should().BeFalse();
            if (!whilePressed)
                _detector.Cancel();
        }
    }

    /// <summary>押した通知の無い、放した通知だけでは数えない。</summary>
    [Fact]
    public void Release_押していなければ数えない()
    {
        _detector.Release(1000).Should().BeFalse();
        _detector.Release(1100).Should().BeFalse();
        Tap(1200).Should().BeFalse();
    }

    /// <summary>
    /// 50 ミリ秒だけ押す。
    /// </summary>
    /// <param name="time">押す時刻。</param>
    /// <returns>知らせたかどうか。</returns>
    private bool Tap(int time)
    {
        _detector.Press(time);
        return _detector.Release(unchecked(time + 50));
    }
}
