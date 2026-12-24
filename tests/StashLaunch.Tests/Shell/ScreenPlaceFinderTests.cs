using StashLaunch.Features.Settings;
using StashLaunch.Shell;
using System.Windows;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="ScreenPlaceFinder"/> のテスト。
/// </summary>
public class ScreenPlaceFinderTests
{
    /// <summary>主画面。</summary>
    private static readonly Int32Rect Main = new(0, 0, 2560, 1440);

    /// <summary>主画面の左にある画面。</summary>
    private static readonly Int32Rect Side = new(-1920, 200, 1920, 1080);

    /// <summary>四隅と上下左右の端を見分ける。隅の近くの端と、画面の内側は、どこでもない。</summary>
    [Theory]
    [InlineData(0, 0, ScreenPlace.TopLeft)]
    [InlineData(2559, 0, ScreenPlace.TopRight)]
    [InlineData(0, 1439, ScreenPlace.BottomLeft)]
    [InlineData(2559, 1439, ScreenPlace.BottomRight)]
    [InlineData(1200, 0, ScreenPlace.Top)]
    [InlineData(1200, 1439, ScreenPlace.Bottom)]
    [InlineData(0, 700, ScreenPlace.Left)]
    [InlineData(2559, 700, ScreenPlace.Right)]
    [InlineData(2540, 0, ScreenPlace.None)]
    [InlineData(0, 20, ScreenPlace.None)]
    [InlineData(1200, 2, ScreenPlace.None)]
    [InlineData(1200, 700, ScreenPlace.None)]
    [InlineData(-1, 700, ScreenPlace.None)]
    public void Find_隅と端を見分ける(int x, int y, ScreenPlace expected) =>
        ScreenPlaceFinder.Find(Main, x, y, (_, _) => false).Should().Be(expected);

    /// <summary>隣の画面へ通り抜けられる端は数えない。隣の画面が無い高さの端は数える。</summary>
    [Theory]
    [InlineData(0, 700, ScreenPlace.None)]
    [InlineData(0, 100, ScreenPlace.Left)]
    [InlineData(0, 1350, ScreenPlace.Left)]
    [InlineData(2559, 700, ScreenPlace.Right)]
    public void Find_隣の画面へ続く端を除く(int x, int y, ScreenPlace expected) =>
        ScreenPlaceFinder.Find(Main, x, y, IsOnSide).Should().Be(expected);

    /// <summary>座標が負の画面でも見分ける。</summary>
    [Fact]
    public void Find_座標が負の画面でも見分ける()
    {
        ScreenPlaceFinder.Find(Side, -1920, 200, (_, _) => false).Should().Be(ScreenPlace.TopLeft);
        ScreenPlaceFinder.Find(Side, -1920, 700, (_, _) => false).Should().Be(ScreenPlace.Left);
    }

    /// <summary>
    /// 座標が、主画面の左にある画面の中かどうかを返す。
    /// </summary>
    /// <param name="x">横の位置。</param>
    /// <param name="y">縦の位置。</param>
    /// <returns>中なら <see langword="true"/>。</returns>
    private static bool IsOnSide(int x, int y) =>
        x >= Side.X && x < Side.X + Side.Width && y >= Side.Y && y < Side.Y + Side.Height;
}
