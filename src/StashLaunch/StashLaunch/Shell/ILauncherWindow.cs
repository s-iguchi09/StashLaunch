namespace StashLaunch.Shell;

/// <summary>
/// ランチャーの窓の出し入れ。
/// </summary>
public interface ILauncherWindow
{
    /// <summary>利用者から見えているかどうか。</summary>
    bool IsOpen { get; }

    /// <summary>
    /// 設定した位置に出し、検索欄へフォーカスを移す。すでに出ているときは前面に戻す。
    /// </summary>
    /// <param name="byMouse">
    /// マウスで呼び出したかどうか。マウスのときは、設定の位置ではなくカーソルの近くに出す。前面に出せないときは出さない。
    /// </param>
    void Open(bool byMouse = false);

    /// <summary>
    /// 隠して、入力の途中だった内容を消す。
    /// </summary>
    void Close();
}
