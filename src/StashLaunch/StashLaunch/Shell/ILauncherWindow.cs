namespace StashLaunch.Shell;

/// <summary>
/// ランチャーの窓の出し入れ。
/// </summary>
public interface ILauncherWindow
{
    /// <summary>利用者から見えているかどうか。</summary>
    bool IsOpen { get; }

    /// <summary>
    /// カーソルのある画面の中央に出し、検索欄へフォーカスを移す。すでに出ているときは前面に戻す。
    /// </summary>
    void Open();

    /// <summary>
    /// 隠して、入力の途中だった内容を消す。
    /// </summary>
    void Close();
}
