namespace StashLaunch.Shell;

/// <summary>
/// ランチャーのウィンドウの表示の切り替え。
/// </summary>
public interface ILauncherWindow
{
    /// <summary>利用者から見えているかどうか。</summary>
    bool IsOpen { get; }

    /// <summary>
    /// 設定した位置に出し、検索欄へフォーカスを移す。すでに出ているときは前面に戻す。
    /// </summary>
    /// <param name="method">
    /// 呼び出した方法。マウスのときは、設定の位置ではなくカーソルの近くに出す。ホットキーやトレイでなければ、前面に出せないときは出さない。
    /// </param>
    void Open(SummonMethod method = SummonMethod.Direct);

    /// <summary>
    /// 隠して、入力の途中だった内容を消す。
    /// </summary>
    void Close();
}
