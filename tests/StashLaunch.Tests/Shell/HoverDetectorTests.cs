using StashLaunch.Features.Settings;
using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="HoverDetector"/> のテスト。
/// </summary>
public class HoverDetectorTests
{
    /// <summary>試すもの。</summary>
    private readonly HoverDetector _detector = new();

    /// <summary>今の時刻(ミリ秒)。50 ミリ秒ずつ進める。</summary>
    private int _now;

    /// <summary>200 ミリ秒止まったら 1 度だけ知らせ、離れて止まり直すとまた知らせる。</summary>
    [Fact]
    public void Update_止まったら1度だけ知らせる()
    {
        Sample(ScreenPlace.None);

        SampleMany(10).Should().Equal(false, false, false, false, true, false, false, false, false, false);
        Sample(ScreenPlace.None);
        SampleMany(5).Should().Equal(false, false, false, false, true);
    }

    /// <summary>止まる前に離れたら知らせず、待つ長さを数え直す。</summary>
    [Fact]
    public void Update_通り過ぎたら知らせない()
    {
        Sample(ScreenPlace.None);

        SampleMany(4).Should().NotContain(true);
        Sample(ScreenPlace.None);
        SampleMany(4).Should().NotContain(true);
    }

    /// <summary>見張り始めたときや、位置を読めなかった後は、一度離れるまで知らせない。</summary>
    [Fact]
    public void Update_初めから隅にあれば離れるまで知らせない()
    {
        SampleMany(10).Should().NotContain(true);
        Sample(ScreenPlace.None);
        _detector.Reset();
        SampleMany(10).Should().NotContain(true);
        Sample(ScreenPlace.None);
        SampleMany(5).Should().Contain(true);
    }

    /// <summary>隅でクリックしたら、離れるまで知らせない。</summary>
    [Fact]
    public void Update_クリックしたら離れるまで知らせない()
    {
        Sample(ScreenPlace.None);
        Sample(ScreenPlace.TopLeft);
        Sample(ScreenPlace.TopLeft, isPressed: true);

        SampleMany(10).Should().NotContain(true);
    }

    /// <summary>ドラッグしたまま隅へ動かしたら、そこでボタンを放しても知らせない。</summary>
    [Fact]
    public void Update_ドラッグしてきたら知らせない()
    {
        Sample(ScreenPlace.None);
        Sample(ScreenPlace.None, isPressed: true);

        SampleMany(10).Should().NotContain(true);
    }

    /// <summary>端に沿って動かしている間は知らせず、止まったら知らせる。</summary>
    [Fact]
    public void Update_端に沿って動かしている間は知らせない()
    {
        Sample(ScreenPlace.None);

        Enumerable.Range(0, 20).Select(i => Sample(ScreenPlace.Top, 100 + (i * 20))).Should().NotContain(true);
        Enumerable.Range(0, 5).Select(_ => Sample(ScreenPlace.Top, 480)).Should().Contain(true);
    }

    /// <summary>
    /// 左上の隅に止めたまま、続けて調べる。
    /// </summary>
    /// <param name="count">回数。</param>
    /// <returns>それぞれの結果。</returns>
    private List<bool> SampleMany(int count) =>
        Enumerable.Range(0, count).Select(_ => Sample(ScreenPlace.TopLeft)).ToList();

    /// <summary>
    /// 50 ミリ秒進めて、1 回調べる。
    /// </summary>
    /// <param name="place">隅か端。</param>
    /// <param name="x">カーソルの横の位置。</param>
    /// <param name="isPressed">ボタンを押しているかどうか。</param>
    /// <returns>知らせたかどうか。</returns>
    private bool Sample(ScreenPlace place, int x = 0, bool isPressed = false) =>
        _detector.Update(TimeSpan.FromMilliseconds(_now += 50), place, x, 0, isPressed);
}
