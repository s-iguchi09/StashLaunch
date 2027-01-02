using StashLaunch.Shell;
using System.Windows;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="WindowPlacement"/> のテスト。
/// </summary>
public class WindowPlacementTests
{
    /// <summary>ウィンドウの大きさ(拡大率100%のとき)。</summary>
    private static readonly Size WindowSize = new(560, 360);

    /// <summary>主画面の中央に置ける。</summary>
    [Fact]
    public void CenterIn_作業領域の中央に置く() =>
        WindowPlacement.CenterIn(new(0, 0, 2560, 1392), WindowSize, 96)
            .Should().Be(new Int32Rect(1000, 516, 560, 360));

    /// <summary>主画面より左にある、座標が負の画面でも中央に置ける。</summary>
    [Fact]
    public void CenterIn_座標が負の画面でも中央に置く() =>
        WindowPlacement.CenterIn(new(-1920, 452, 1920, 1032), WindowSize, 96)
            .Should().Be(new Int32Rect(-1240, 788, 560, 360));

    /// <summary>拡大率に合わせて大きさを変える。</summary>
    [Fact]
    public void CenterIn_拡大率に合わせて大きくする() =>
        WindowPlacement.CenterIn(new(0, 0, 3840, 2100), WindowSize, 144)
            .Should().Be(new Int32Rect(1500, 780, 840, 540));

    /// <summary>入りきらないウィンドウは作業領域に収める。</summary>
    [Fact]
    public void CenterIn_入りきらないときは作業領域に収める() =>
        WindowPlacement.CenterIn(new(10, 20, 800, 300), WindowSize, 192)
            .Should().Be(new Int32Rect(10, 20, 800, 300));

    /// <summary>カーソルの近くに置くとき、ウィンドウの中央をカーソルに合わせる。</summary>
    [Fact]
    public void NearCursor_ウィンドウの中央をカーソルに合わせる() =>
        WindowPlacement.NearCursor(new(0, 0, 2560, 1392), 1000, 600, WindowSize, 96)
            .Should().Be(new Int32Rect(720, 420, 560, 360));

    /// <summary>カーソルの近くに置くとき、作業領域からはみ出す分は内側へずらす。</summary>
    [Fact]
    public void NearCursor_はみ出す分は内側へずらす() =>
        WindowPlacement.NearCursor(new(-1920, 0, 1920, 1032), -1900, 1020, WindowSize, 96)
            .Should().Be(new Int32Rect(-1920, 672, 560, 360));
}
