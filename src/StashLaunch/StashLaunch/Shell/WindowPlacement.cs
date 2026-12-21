using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// 窓を置く位置を計算する。
/// </summary>
internal static class WindowPlacement
{
    /// <summary>拡大率100%のときの DPI。</summary>
    private const double BaseDpi = 96;

    /// <summary>
    /// 作業領域の中央に置くときの範囲を計算する。入りきらないときは作業領域に収める。
    /// </summary>
    /// <param name="workArea">作業領域(物理ピクセル)。</param>
    /// <param name="size">窓の大きさ(拡大率100%のとき)。</param>
    /// <param name="dpi">作業領域のある画面の DPI。</param>
    /// <returns>窓を置く範囲(物理ピクセル)。</returns>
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
}
