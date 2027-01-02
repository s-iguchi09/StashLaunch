using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// ウィンドウを置く位置を計算する。
/// </summary>
internal static class WindowPlacement
{
    /// <summary>拡大率100%のときの DPI。</summary>
    private const double BaseDpi = 96;

    /// <summary>
    /// 作業領域の中央に置くときの範囲を計算する。入りきらないときは作業領域に収める。
    /// </summary>
    /// <param name="workArea">作業領域(物理ピクセル)。</param>
    /// <param name="size">ウィンドウの大きさ(拡大率100%のとき)。</param>
    /// <param name="dpi">作業領域のある画面の DPI。</param>
    /// <returns>ウィンドウを置く範囲(物理ピクセル)。</returns>
    public static Int32Rect CenterIn(Int32Rect workArea, Size size, uint dpi)
    {
        var width = Math.Min((int)Math.Round(size.Width * dpi / BaseDpi), workArea.Width);
        var height = Math.Min((int)Math.Round(size.Height * dpi / BaseDpi), workArea.Height);
        return new(
            workArea.X + ((workArea.Width - width) / 2),
            workArea.Y + ((workArea.Height - height) / 2),
            width,
            height);
    }

    /// <summary>
    /// カーソルの近くに置くときの範囲を計算する。ウィンドウの中央をカーソルに合わせ、作業領域からはみ出す分は内側へずらす。
    /// </summary>
    /// <param name="workArea">作業領域(物理ピクセル)。</param>
    /// <param name="cursorX">カーソルの位置(横、物理ピクセル)。</param>
    /// <param name="cursorY">カーソルの位置(縦、物理ピクセル)。</param>
    /// <param name="size">ウィンドウの大きさ(拡大率100%のとき)。</param>
    /// <param name="dpi">作業領域のある画面の DPI。</param>
    /// <returns>ウィンドウを置く範囲(物理ピクセル)。</returns>
    public static Int32Rect NearCursor(Int32Rect workArea, int cursorX, int cursorY, Size size, uint dpi)
    {
        var width = Math.Min((int)Math.Round(size.Width * dpi / BaseDpi), workArea.Width);
        var height = Math.Min((int)Math.Round(size.Height * dpi / BaseDpi), workArea.Height);
        var x = Math.Clamp(cursorX - (width / 2), workArea.X, workArea.X + workArea.Width - width);
        var y = Math.Clamp(cursorY - (height / 2), workArea.Y, workArea.Y + workArea.Height - height);
        return new(x, y, width, height);
    }

    /// <summary>
    /// 作業領域の大きさを、拡大率100%のときの大きさに直す。
    /// </summary>
    /// <param name="workArea">作業領域(物理ピクセル)。</param>
    /// <param name="dpi">作業領域のある画面の DPI。</param>
    /// <returns>拡大率100%のときの大きさ。</returns>
    public static Size ToDeviceIndependent(Int32Rect workArea, uint dpi) =>
        new(workArea.Width * BaseDpi / dpi, workArea.Height * BaseDpi / dpi);
}
