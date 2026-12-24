namespace StashLaunch.Shell;

/// <summary>
/// いま押しているキーを覚えておく。
/// </summary>
/// <remarks>
/// 管理者として動くアプリを使っている間などは、放した通知が届かないことがある。
/// 押したままだと思い込み続けないよう、確かめるたびに今の状態も読み、放されていたものは次から忘れる。
/// </remarks>
/// <param name="isPressedNow">キーをいま押しているかを読む処理。</param>
internal sealed class HeldKeys(Func<int, bool> isPressedNow)
{
    /// <summary>押した通知が届き、放した通知がまだ届いていないキー。</summary>
    private readonly HashSet<int> _keys = [];

    /// <summary>
    /// キーを押したときに呼ぶ。
    /// </summary>
    /// <param name="virtualKey">仮想キー。</param>
    public void Press(int virtualKey)
    {
        // 日本語キーボードの「半角/全角」や「英数」などは、放しても押したままと読めることがある
        if (virtualKey is < 0xF0 or > 0xF6)
            _keys.Add(virtualKey);
    }

    /// <summary>
    /// キーを放したときに呼ぶ。
    /// </summary>
    /// <param name="virtualKey">仮想キー。</param>
    public void Release(int virtualKey) => _keys.Remove(virtualKey);

    /// <summary>
    /// 押しているキーがあるかどうかを返す。
    /// 放されていても、その通知をまだ受け取っていなければ、今回だけは押しているとみなす。通知の処理が遅れているだけのことがあるため。
    /// </summary>
    /// <returns>あれば <see langword="true"/>。</returns>
    public bool Any()
    {
        var hasKeys = _keys.Count > 0;
        _keys.RemoveWhere(key => !isPressedNow(key));
        return hasKeys;
    }

    /// <summary>
    /// すべて忘れる。通知を受け取っていなかった間に、放されているかもしれないときに呼ぶ。
    /// </summary>
    public void Clear() => _keys.Clear();
}
