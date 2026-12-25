namespace StashLaunch.Shell;

/// <summary>
/// 決まった回数のクリックをしたかどうかを判断する。ドラッグや長押しは数えない。
/// </summary>
/// <param name="count">知らせるまでのクリックの回数。</param>
/// <param name="readLimits">クリックとみなす範囲を読む処理。Windows の設定は使っている間に変わるので、1 回目を押すたびに読む。</param>
internal sealed class ClickDetector(int count, Func<ClickLimits> readLimits)
{
    /// <summary>1 回のクリックとみなす、押してから放すまでの長さの上限(ミリ秒)。</summary>
    private const int MaxHold = 500;

    /// <summary>ボタンを押していて、クリックになるかもしれないかどうか。この間だけ、カーソルの動きを渡す。</summary>
    public bool IsPressed { get; private set; }

    /// <summary>続けてクリックした回数。押している途中のものも含む。</summary>
    private int _clicks;

    /// <summary>いま数えているクリックに使う範囲。</summary>
    private ClickLimits _limits;

    /// <summary>最後に押した時刻。</summary>
    private int _downAt;

    /// <summary>最後に押した位置。</summary>
    private (int X, int Y) _origin;

    /// <summary>
    /// ボタンを押したときに呼ぶ。
    /// </summary>
    /// <param name="time">時刻(ミリ秒)。桁あふれで負の値に戻ってもよい。</param>
    /// <param name="x">カーソルの位置(横)。</param>
    /// <param name="y">カーソルの位置(縦)。</param>
    public void Press(int time, int x, int y)
    {
        // 2 台のマウスを使うなどして、放す前にもう一度押したときは、続けてクリックしたとみなさない
        var continues = !IsPressed
            && _clicks > 0
            && unchecked((uint)(time - _downAt)) <= (uint)_limits.MaxGap
            && IsNear(x, y, _limits.Gap);
        if (!continues)
            _limits = readLimits();

        _clicks = continues ? _clicks + 1 : 1;
        _downAt = time;
        _origin = (x, y);
        IsPressed = true;
    }

    /// <summary>
    /// ボタンを押している間にカーソルが動いたときに呼ぶ。一度でも離れたら、元の位置に戻って放してもクリックとみなさない。
    /// </summary>
    /// <param name="x">カーソルの位置(横)。</param>
    /// <param name="y">カーソルの位置(縦)。</param>
    public void Move(int x, int y)
    {
        if (IsPressed && !IsNear(x, y, _limits.Drag))
            Cancel();
    }

    /// <summary>
    /// ボタンを放したときに呼び、決まった回数のクリックが済んだかを返す。
    /// </summary>
    /// <param name="time">時刻(ミリ秒)。</param>
    /// <param name="x">カーソルの位置(横)。</param>
    /// <param name="y">カーソルの位置(縦)。</param>
    /// <returns>済んだら <see langword="true"/>。</returns>
    public bool Release(int time, int x, int y)
    {
        IsPressed = false;
        if (_clicks == 0)
            return false;

        if (unchecked((uint)(time - _downAt)) > MaxHold || !IsNear(x, y, _limits.Drag))
        {
            _clicks = 0;
            return false;
        }

        if (_clicks < count)
            return false;

        _clicks = 0;
        return true;
    }

    /// <summary>
    /// ほかのボタンを押したときや、対象ではない場所で押したときに呼び、数え直す。
    /// </summary>
    public void Cancel()
    {
        _clicks = 0;
        IsPressed = false;
    }

    /// <summary>
    /// 最後に押した位置の近くかどうかを返す。
    /// </summary>
    /// <param name="x">カーソルの位置(横)。</param>
    /// <param name="y">カーソルの位置(縦)。</param>
    /// <param name="tolerance">近いとみなす、横と縦の長さ。</param>
    /// <returns>近ければ <see langword="true"/>。</returns>
    private bool IsNear(int x, int y, (int X, int Y) tolerance) =>
        Math.Abs(x - _origin.X) <= tolerance.X && Math.Abs(y - _origin.Y) <= tolerance.Y;
}

/// <summary>
/// クリックとみなす範囲。
/// </summary>
/// <param name="MaxGap">続けてクリックしたとみなす、押してから次に押すまでの長さの上限(ミリ秒)。</param>
/// <param name="Gap">続けてクリックしたとみなす、押した位置どうしの横と縦のずれの上限(物理ピクセル)。</param>
/// <param name="Drag">ドラッグとみなさない、押している間の横と縦の動きの上限(物理ピクセル)。</param>
internal readonly record struct ClickLimits(int MaxGap, (int X, int Y) Gap, (int X, int Y) Drag);
