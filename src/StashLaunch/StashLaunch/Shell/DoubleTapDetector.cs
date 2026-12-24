namespace StashLaunch.Shell;

/// <summary>
/// Ctrl だけを続けて 2 回押したかどうかを判断する。
/// </summary>
/// <remarks>
/// Ctrl+C のような組み合わせや、Ctrl を押しながらのクリックを続けたときに知らせないよう、
/// 押してから放すまでにほかの操作が入ったものは数えない。
/// </remarks>
internal sealed class DoubleTapDetector
{
    /// <summary>1 回押したとみなす、押してから放すまでの長さの上限(ミリ秒)。</summary>
    private const int MaxHold = 300;

    /// <summary>続けて押したとみなす、放してから次に押すまでの長さの上限(ミリ秒)。</summary>
    private const int MaxGap = 300;

    /// <summary>Ctrl を押しているかどうか。押したままのときに続けて届く通知を除くのに使う。</summary>
    private bool _isDown;

    /// <summary>いまの押し下げの間に、ほかの操作が入っていないかどうか。</summary>
    private bool _isClean;

    /// <summary>Ctrl を押した時刻。</summary>
    private int _downAt;

    /// <summary>1 回目を放した時刻。1 回目が済んでいなければ <see langword="null"/>。</summary>
    private int? _firstUpAt;

    /// <summary>
    /// Ctrl を押したときに呼ぶ。
    /// </summary>
    /// <param name="time">時刻(ミリ秒)。桁あふれで負の値に戻ってもよい。</param>
    /// <param name="isAlone">ほかのキーやマウスのボタンを押していないかどうか。押していれば、数えない。</param>
    public void Press(int time, bool isAlone = true)
    {
        if (_isDown)
            return;

        _isDown = true;
        _isClean = isAlone;
        _downAt = time;
        if (_firstUpAt is { } firstUpAt && unchecked((uint)(time - firstUpAt)) > MaxGap)
            _firstUpAt = null;
    }

    /// <summary>
    /// Ctrl を放したときに呼び、2 回押したと判断したかを返す。
    /// </summary>
    /// <param name="time">時刻(ミリ秒)。</param>
    /// <returns>2 回押したと判断したら <see langword="true"/>。</returns>
    public bool Release(int time)
    {
        if (!_isDown)
            return false;

        _isDown = false;
        if (!_isClean || unchecked((uint)(time - _downAt)) > MaxHold)
        {
            _firstUpAt = null;
            return false;
        }

        if (_firstUpAt is null)
        {
            _firstUpAt = time;
            return false;
        }

        _firstUpAt = null;
        return true;
    }

    /// <summary>
    /// ほかのキーを押したとき、マウスのボタンやホイールを動かしたときに呼び、数え直す。
    /// </summary>
    public void Cancel()
    {
        _isClean = false;
        _firstUpAt = null;
    }

    /// <summary>
    /// 押しているかどうかも含めて、初めの状態に戻す。通知を受け取っていなかった間に、放されているかもしれないときに呼ぶ。
    /// </summary>
    public void Reset()
    {
        _isDown = false;
        Cancel();
    }
}
