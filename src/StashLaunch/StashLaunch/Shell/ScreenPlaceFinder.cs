using StashLaunch.Features.Settings;
using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// カーソルが画面のどの隅や端にあるかを調べる。
/// </summary>
internal static class ScreenPlaceFinder
{
    /// <summary>端とみなす幅(物理ピクセル)。</summary>
    private const int EdgeThickness = 2;

    /// <summary>
    /// 端のうち、隅に近いので端とみなさない長さ(物理ピクセル)。
    /// 上の端を選んでいるときに、最大化したウィンドウの「閉じる」ボタンを押そうとしてウィンドウが開くのを防ぐ。
    /// </summary>
    private const int CornerLength = 64;

    /// <summary>
    /// カーソルのある隅か端を返す。
    /// </summary>
    /// <param name="monitor">カーソルのある画面の範囲(物理ピクセル)。</param>
    /// <param name="x">カーソルの位置(横、物理ピクセル)。</param>
    /// <param name="y">カーソルの位置(縦、物理ピクセル)。</param>
    /// <param name="hasMonitorAt">座標に画面があるかを調べる処理。</param>
    /// <returns>隅か端。どちらでもなければ <see cref="ScreenPlace.None"/>。隣の画面へ通り抜けられる端も <see cref="ScreenPlace.None"/>。</returns>
    public static ScreenPlace Find(Int32Rect monitor, int x, int y, Func<int, int, bool> hasMonitorAt)
    {
        var left = x - monitor.X;
        var top = y - monitor.Y;
        var right = monitor.Width - 1 - left;
        var bottom = monitor.Height - 1 - top;

        // 画面の外の座標(画面の構成が変わった直後など)は、どこでもないとみなす
        if (left < 0 || top < 0 || right < 0 || bottom < 0)
            return ScreenPlace.None;

        var isLeft = left < EdgeThickness;
        var isTop = top < EdgeThickness;
        var isRight = right < EdgeThickness;
        var isBottom = bottom < EdgeThickness;

        if (isTop && isLeft)
            return ScreenPlace.TopLeft;
        if (isTop && isRight)
            return ScreenPlace.TopRight;
        if (isBottom && isLeft)
            return ScreenPlace.BottomLeft;
        if (isBottom && isRight)
            return ScreenPlace.BottomRight;

        var isAwayFromSides = left >= CornerLength && right >= CornerLength;
        var isAwayFromTopAndBottom = top >= CornerLength && bottom >= CornerLength;
        if (isTop && isAwayFromSides && !hasMonitorAt(x, monitor.Y - 1))
            return ScreenPlace.Top;
        if (isBottom && isAwayFromSides && !hasMonitorAt(x, monitor.Y + monitor.Height))
            return ScreenPlace.Bottom;
        if (isLeft && isAwayFromTopAndBottom && !hasMonitorAt(monitor.X - 1, y))
            return ScreenPlace.Left;
        if (isRight && isAwayFromTopAndBottom && !hasMonitorAt(monitor.X + monitor.Width, y))
            return ScreenPlace.Right;
        return ScreenPlace.None;
    }
}
