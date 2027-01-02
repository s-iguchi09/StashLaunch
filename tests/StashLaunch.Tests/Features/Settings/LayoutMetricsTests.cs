using StashLaunch.Features.Settings;
using System.Windows;

namespace StashLaunch.Tests.Features.Settings;

/// <summary>
/// <see cref="LayoutMetrics"/> のテスト。
/// </summary>
public sealed class LayoutMetricsTests
{
    /// <summary>十分に広い画面。</summary>
    private static readonly Size LargeScreen = new(3840, 2100);

    /// <summary>既定(6列 × 3行・中)は、これまでのウィンドウの大きさになる。</summary>
    [Fact]
    public void From_既定はこれまでのウィンドウの大きさ()
    {
        var metrics = LayoutMetrics.From(new AppSettings(), LargeScreen);

        (metrics.Columns, metrics.Rows).Should().Be((6, 3));
        (metrics.WindowWidth, metrics.WindowHeight).Should().Be((560, 492));
        metrics.Scale.Should().Be(1.0);
    }

    /// <summary>最小(3 × 1・小)から最大(10 × 8・大)まで、広い画面では設定どおりの数になる。</summary>
    [Theory]
    [InlineData(3, 1, TileSize.Small, 66, 69)]
    [InlineData(10, 8, TileSize.Large, 110, 115)]
    public void From_広い画面では設定どおり(int columns, int rows, TileSize size, double cellWidth, double cellHeight)
    {
        var metrics = LayoutMetrics.From(new AppSettings { Columns = columns, Rows = rows, TileSize = size }, LargeScreen);

        (metrics.Columns, metrics.Rows).Should().Be((columns, rows));
        (metrics.CellWidth, metrics.CellHeight).Should().Be((cellWidth, cellHeight));
        metrics.WindowWidth.Should().Be(columns * cellWidth + LayoutMetrics.HorizontalChrome);
        metrics.WindowHeight.Should().Be(rows * cellHeight + LayoutMetrics.VerticalChrome);
    }

    /// <summary>画面に収まらなければ、行と列を減らして収める。</summary>
    [Fact]
    public void From_収まらなければ行と列を減らす()
    {
        var screen = new Size(1024, 728);

        var metrics = LayoutMetrics.From(new AppSettings { Columns = 10, Rows = 8, TileSize = TileSize.Large }, screen);

        metrics.WindowWidth.Should().BeLessThanOrEqualTo(screen.Width);
        metrics.WindowHeight.Should().BeLessThanOrEqualTo(screen.Height);
        (metrics.Columns, metrics.Rows).Should().Be((9, 4));
    }

    /// <summary>縦型のリストは1列で、高さは同じ行の数のグリッドと同じくらいにし、自動のタブにはグリッドと同じ数を出す。</summary>
    [Fact]
    public void From_縦型のリストは1列でグリッドと同じ数を出す()
    {
        var settings = new AppSettings { Layout = BoardLayout.List, Columns = 6, Rows = 3 };

        var metrics = LayoutMetrics.From(settings, new Size(1920, 1040));
        var grid = LayoutMetrics.From(settings with { Layout = BoardLayout.Grid }, new Size(1920, 1040));

        metrics.IsList.Should().BeTrue();
        (metrics.Columns, metrics.Rows).Should().Be((1, 5));
        metrics.WindowWidth.Should().Be(grid.WindowWidth);
        metrics.WindowHeight.Should().BeLessThanOrEqualTo(grid.WindowHeight);
        metrics.ItemCapacity.Should().Be(18);
    }

    /// <summary>最小でも収まらない画面では、最小のままにする。</summary>
    [Fact]
    public void From_最小でも収まらなければ最小のまま()
    {
        var metrics = LayoutMetrics.From(new AppSettings { TileSize = TileSize.Large }, new Size(100, 100));

        (metrics.Columns, metrics.Rows).Should().Be((AppSettings.MinColumns, AppSettings.MinRows));
    }
}
