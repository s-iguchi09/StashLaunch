namespace StashLaunch.Features.Settings;

/// <summary>
/// 検索欄が空のときの、登録した項目の並べ方。
/// </summary>
public enum BoardLayout
{
    /// <summary>アイコンのグリッド。</summary>
    Grid,

    /// <summary>名前とパスを 1 行ずつ並べる縦型のリスト。</summary>
    List,
}

/// <summary>
/// マスの大きさ。settings.json に読めない値が書かれていたときに既定の「中」になるよう、中を 0 にしている。
/// </summary>
public enum TileSize
{
    /// <summary>中。</summary>
    Medium = 0,

    /// <summary>小。中の約 0.75 倍。</summary>
    Small = 1,

    /// <summary>大。中の約 1.25 倍。</summary>
    Large = 2,
}

/// <summary>
/// 窓を出したときに開くタブ。
/// </summary>
public enum InitialTab
{
    /// <summary>最初のタブ(利用者が登録するタブの先頭)。</summary>
    FirstTab,

    /// <summary>「よく使う」タブ。</summary>
    Frequent,

    /// <summary>前回開いていたタブ。</summary>
    LastOpened,
}

/// <summary>
/// 窓を出す位置。
/// </summary>
public enum WindowPosition
{
    /// <summary>マウスカーソルのある画面の中央。</summary>
    CursorMonitorCenter,

    /// <summary>プライマリ画面の中央。</summary>
    PrimaryMonitorCenter,

    /// <summary>マウスカーソルの近く。画面からはみ出す分は内側へずらす。</summary>
    NearCursor,
}
