using StashLaunch.Features.Settings;

namespace StashLaunch.Shell;

/// <summary>
/// カーソルが画面の隅か端で止まったかどうかを判断する。
/// </summary>
/// <remarks>
/// 1回止まるごとに 1 度だけ知らせ、隅や端から離れるまでは知らせ直さない。
/// 見張り始めたときにすでに隅にあったカーソルでは知らせないよう、一度離れるのを待ってから始める。
/// </remarks>
internal sealed class HoverDetector
{
    /// <summary>止まったとみなすまでの長さ。通り過ぎただけのときに知らせないため。</summary>
    public static readonly TimeSpan Dwell = TimeSpan.FromMilliseconds(200);

    /// <summary>止まっているとみなす、カーソルの動きの幅(物理ピクセル)。端に沿って動かしている間は、止まったとみなさない。</summary>
    private const int Tolerance = 8;

    /// <summary>隅や端から一度離れていて、次に止まったら知らせてよいかどうか。</summary>
    private bool _isArmed;

    /// <summary>いま止まっている隅か端。</summary>
    private ScreenPlace _place;

    /// <summary>止まり始めた位置。</summary>
    private (int X, int Y) _origin;

    /// <summary>止まり始めた時刻。</summary>
    private TimeSpan _since;

    /// <summary>
    /// 今のカーソルの状態を渡し、止まったと判断したかを返す。
    /// </summary>
    /// <param name="now">今の時刻。増えていく値なら、どこからの長さでもよい。</param>
    /// <param name="place">カーソルのある隅か端。使う場所でなければ <see cref="ScreenPlace.None"/>。</param>
    /// <param name="x">カーソルの位置(横)。</param>
    /// <param name="y">カーソルの位置(縦)。</param>
    /// <param name="isPressed">マウスのボタンが押されているか、前に調べてから押されたかどうか。</param>
    /// <returns>止まったと判断したら <see langword="true"/>。</returns>
    public bool Update(TimeSpan now, ScreenPlace place, int x, int y, bool isPressed)
    {
        if (place == ScreenPlace.None)
        {
            // ウィンドウをドラッグして端へ寄せている途中などは、ボタンを放すまで待つ
            _isArmed = !isPressed;
            _place = ScreenPlace.None;
            return false;
        }

        // そこにあるものをクリックしたので、呼び出すつもりではない
        if (isPressed)
            _isArmed = false;
        if (!_isArmed)
            return false;

        if (place != _place || Math.Abs(x - _origin.X) > Tolerance || Math.Abs(y - _origin.Y) > Tolerance)
        {
            _place = place;
            _origin = (x, y);
            _since = now;
            return false;
        }

        if (now - _since < Dwell)
            return false;

        _isArmed = false;
        return true;
    }

    /// <summary>
    /// カーソルの位置を読めなかったときに呼ぶ。次に隅や端から離れるまで知らせない。
    /// </summary>
    public void Reset()
    {
        _isArmed = false;
        _place = ScreenPlace.None;
    }
}
