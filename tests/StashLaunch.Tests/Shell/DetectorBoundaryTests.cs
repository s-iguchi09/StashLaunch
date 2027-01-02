using StashLaunch.Features.Settings;
using StashLaunch.Shell;
using System.Windows;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// 呼び出しの操作を見分ける処理と、ウィンドウの位置の計算の、境目の値のテスト。
/// </summary>
public class DetectorBoundaryTests
{
    /// <summary>押している長さがちょうど上限なら1回のクリックとみなし、1 ミリ秒でも超えたらみなさない。</summary>
    [Theory]
    [InlineData(1500, true)]
    [InlineData(1501, false)]
    public void Click_長押しの境目(int released, bool expected)
    {
        var detector = new ClickDetector(1, () => new ClickLimits(0, (0, 0), (8, 8)));
        detector.Press(1000, 0, 0);
        detector.Release(released, 0, 0).Should().Be(expected);
    }

    /// <summary>座標が負の画面でも、ずれの境目を正しく見る。</summary>
    [Theory]
    [InlineData(-1912, 3, true)]
    [InlineData(-1911, -5, false)]
    public void Click_負の座標のずれの境目(int x, int y, bool expected)
    {
        var detector = new ClickDetector(1, () => new ClickLimits(0, (0, 0), (8, 8)));
        detector.Press(1000, -1920, -5);
        detector.Release(1050, x, y).Should().Be(expected);
    }

    /// <summary>ダブルクリックの間隔は、時刻の桁があふれる所でも、ちょうど上限まで認める。</summary>
    [Theory]
    [InlineData(1000, 500, true)]
    [InlineData(1000, 501, false)]
    [InlineData(int.MaxValue - 100, 500, true)]
    [InlineData(int.MaxValue - 100, 501, false)]
    public void Click_ダブルクリックの間隔の境目(int first, int gap, bool expected)
    {
        var detector = new ClickDetector(2, () => new ClickLimits(500, (2, 2), (4, 4)));
        detector.Press(first, 0, 0);
        detector.Release(unchecked(first + 50), 0, 0).Should().BeFalse();
        detector.Press(unchecked(first + gap), 0, 0);
        detector.Release(unchecked(first + gap + 50), 0, 0).Should().Be(expected);
    }

    /// <summary>押していないのに放した知らせが来ても、クリックとみなさない。</summary>
    [Fact]
    public void Click_押していなければ放しても何もしない()
    {
        var detector = new ClickDetector(1, () => new ClickLimits(0, (0, 0), (8, 8)));
        detector.Move(5, 5);
        detector.Release(1000, 0, 0).Should().BeFalse();
    }

    /// <summary>キーの2回押しは、間隔と押す長さがちょうど上限のときまで認める。</summary>
    [Theory]
    [InlineData(1350, 1400, true)]
    [InlineData(1351, 1400, false)]
    [InlineData(1200, 1500, true)]
    [InlineData(1200, 1501, false)]
    public void DoubleTap_間隔と押す長さの境目(int pressed, int released, bool expected)
    {
        var detector = new DoubleTapDetector();
        detector.Press(1000);
        detector.Release(1050).Should().BeFalse();
        detector.Press(pressed);
        detector.Release(released).Should().Be(expected);
    }

    /// <summary>止まった時間がちょうど 200 ミリ秒になったら知らせる。</summary>
    [Theory]
    [InlineData(199, false)]
    [InlineData(200, true)]
    public void Hover_止まる長さの境目(int milliseconds, bool expected)
    {
        var detector = new HoverDetector();
        detector.Update(TimeSpan.Zero, ScreenPlace.None, 500, 500, false);
        detector.Update(TimeSpan.FromMilliseconds(10), ScreenPlace.TopLeft, 0, 0, false).Should().BeFalse();
        detector.Update(TimeSpan.FromMilliseconds(10 + milliseconds), ScreenPlace.TopLeft, 0, 0, false).Should().Be(expected);
    }

    /// <summary>隅と辺の境目と、画面の外を見分ける。</summary>
    [Theory]
    [InlineData(1200, 1, ScreenPlace.Top)]
    [InlineData(1200, 2, ScreenPlace.None)]
    [InlineData(63, 0, ScreenPlace.None)]
    [InlineData(64, 0, ScreenPlace.Top)]
    [InlineData(2495, 0, ScreenPlace.Top)]
    [InlineData(2496, 0, ScreenPlace.None)]
    [InlineData(2560, 700, ScreenPlace.None)]
    [InlineData(1200, 1440, ScreenPlace.None)]
    public void ScreenPlace_隅と辺の境目(int x, int y, ScreenPlace expected) =>
        ScreenPlaceFinder.Find(new(0, 0, 2560, 1440), x, y, (_, _) => false).Should().Be(expected);

    /// <summary>作業領域より大きいウィンドウや、作業領域の外のカーソルでも、作業領域の中に収める。</summary>
    [Fact]
    public void NearCursor_収まらないときも作業領域に収める()
    {
        WindowPlacement.NearCursor(new(10, 20, 800, 300), 400, 100, new(560, 360), 192).Should().Be(new Int32Rect(10, 20, 800, 300));
        WindowPlacement.NearCursor(new(0, 0, 2560, 1392), 2559, 1439, new(560, 360), 96).Should().Be(new Int32Rect(2000, 1032, 560, 360));
    }

    /// <summary>拡大率を除いた作業領域の大きさを返す。</summary>
    [Theory]
    [InlineData(144u, 2560, 1400)]
    [InlineData(120u, 3072, 1680)]
    public void ToDeviceIndependent_拡大率を除く(uint dpi, double width, double height) =>
        WindowPlacement.ToDeviceIndependent(new(0, 0, 3840, 2100), dpi).Should().Be(new Size(width, height));
}
