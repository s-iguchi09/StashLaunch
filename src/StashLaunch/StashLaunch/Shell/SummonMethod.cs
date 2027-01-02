namespace StashLaunch.Shell;

/// <summary>
/// ウィンドウを呼び出した方法。出す位置と、前面に出す権利の扱いが変わる。
/// </summary>
public enum SummonMethod
{
    /// <summary>ホットキーやトレイ。前面に出す権利が付いてくる。設定の位置に出す。</summary>
    Direct,

    /// <summary>Ctrl の2回押し。前面に出す権利は付いてこない。設定の位置に出す。</summary>
    DoubleTap,

    /// <summary>マウス。前面に出す権利は付いてこない。カーソルの近くに出す。</summary>
    Mouse,
}
