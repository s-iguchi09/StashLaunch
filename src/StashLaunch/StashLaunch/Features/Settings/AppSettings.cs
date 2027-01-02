namespace StashLaunch.Features.Settings;

/// <summary>
/// settings.json に保存する利用者の設定。書かれていない項目は既定値になる。
/// </summary>
public sealed record AppSettings
{
    /// <summary>
    /// ウィンドウを開くホットキーの既定値。
    /// PowerToys の既定キー(Run の Alt+Space、コマンドパレットの Win+Alt+Space など)と重ならないものを選んでいる。
    /// </summary>
    public const string DefaultShowHotkey = "Alt+Shift+Space";

    /// <summary>ウィンドウを開くホットキー。「Ctrl+Alt+S」のように書く。</summary>
    public string ShowHotkey { get; init; } = DefaultShowHotkey;

    /// <summary>エクスプローラーで選んでいる項目を登録するホットキーの既定値。</summary>
    public const string DefaultStashHotkey = "Ctrl+Alt+P";

    /// <summary>エクスプローラーで選んでいる項目を登録するホットキー。空なら使わない。</summary>
    public string StashHotkey { get; init; } = DefaultStashHotkey;

    /// <summary>Ctrl を続けて2回押したら、ウィンドウの表示を切り替えるか。</summary>
    public bool SummonByDoubleTap { get; init; }

    /// <summary>ホイールをクリックしたら、ウィンドウを開くか。</summary>
    public bool SummonByWheelClick { get; init; }

    /// <summary>デスクトップの何もない所をダブルクリックしたら、ウィンドウを開くか。</summary>
    public bool SummonByDesktopDoubleClick { get; init; }

    /// <summary>カーソルを画面の隅や端で止めたら、ウィンドウを開くか。</summary>
    public bool SummonByMouse { get; init; }

    /// <summary>ウィンドウを開く隅と端。</summary>
    private readonly IReadOnlyList<ScreenPlace> _summonPlaces = [ScreenPlace.TopLeft];

    /// <summary>
    /// カーソルを止めたらウィンドウを開く、画面の隅と端。<see cref="SummonByMouse"/> のときだけ使う。
    /// 重なりと読めない値は除いて並べ直し、null なら既定の左上の隅にする。
    /// </summary>
    public IReadOnlyList<ScreenPlace> SummonPlaces
    {
        get => _summonPlaces;
        init => _summonPlaces = value?.Where(place => place != ScreenPlace.None).Distinct().Order().ToList() ?? [ScreenPlace.TopLeft];
    }

    /// <summary>検索の索引に入れるフォルダ。</summary>
    private readonly IReadOnlyList<string> _indexFolders = [];

    /// <summary>
    /// 検索の索引に入れるフォルダ(絶対パス)。中のファイルとフォルダを、下の階層まで索引に入れる。
    /// settings.json に null や空の要素が書かれていても、それを除いた一覧にする。
    /// </summary>
    public IReadOnlyList<string> IndexFolders
    {
        get => _indexFolders;
        init => _indexFolders = value?.Where(folder => !string.IsNullOrWhiteSpace(folder)).ToList() ?? [];
    }

    /// <summary>グリッドの列数の最小値。</summary>
    public const int MinColumns = 3;

    /// <summary>グリッドの列数の最大値。日本語のキーボードの、文字の段のキーの数に合わせている。</summary>
    public const int MaxColumns = 12;

    /// <summary>グリッドの行数(リストの表示数)の最小値。</summary>
    public const int MinRows = 1;

    /// <summary>グリッドの行数(リストの表示数)の最大値。</summary>
    public const int MaxRows = 8;

    /// <summary>グリッドの列数の既定値。</summary>
    public const int DefaultColumns = 6;

    /// <summary>グリッドの行数(リストの表示数)の既定値。</summary>
    public const int DefaultRows = 3;

    /// <summary>グリッドの列数。範囲外の値は範囲に収める。</summary>
    private readonly int _columns = DefaultColumns;

    /// <summary>グリッドの行数。範囲外の値は範囲に収める。</summary>
    private readonly int _rows = DefaultRows;

    /// <summary>検索欄が空のときの、登録した項目の並べ方。</summary>
    public BoardLayout Layout { get; init; } = BoardLayout.Grid;

    /// <summary>グリッドの列数(横の個数)。3〜12。範囲外の値は範囲に収める。</summary>
    public int Columns
    {
        get => _columns;
        init => _columns = Math.Clamp(value, MinColumns, MaxColumns);
    }

    /// <summary>グリッドの行数、リストでは表示する行の数。1〜8。範囲外の値は範囲に収める。</summary>
    public int Rows
    {
        get => _rows;
        init => _rows = Math.Clamp(value, MinRows, MaxRows);
    }

    /// <summary>マスの大きさ。マスの大きさと列数・行数から、ウィンドウの大きさを決める。</summary>
    public TileSize TileSize { get; init; } = TileSize.Medium;

    /// <summary>グリッドで、アイコンの下に名前を出すか。出さないときは説明(ツールチップ)だけにする。</summary>
    public bool ShowLabels { get; init; } = true;

    /// <summary>新しい版を自動で確かめ、更新するか。</summary>
    public bool AutoUpdate { get; init; } = true;

    /// <summary>利用者が飛ばすことにした版。もっと新しい版が出るまで知らせない。なければ <see langword="null"/>。</summary>
    public string? SkippedVersion { get; init; }

    /// <summary>利用者が、次に起動したときに更新することを選んだ版。なければ <see langword="null"/>。自動の更新を切ると消える。</summary>
    public string? ApprovedVersion { get; init; }

    /// <summary>ウィンドウを開いたときに開くタブ。</summary>
    public InitialTab InitialTab { get; init; } = InitialTab.FirstTab;

    /// <summary>ウィンドウを開く位置。</summary>
    public WindowPosition WindowPosition { get; init; } = WindowPosition.CursorMonitorCenter;

    /// <summary>フォーカスが外れたらウィンドウを隠すか。ウィンドウの📌で一時的に止められる。</summary>
    public bool AutoHide { get; init; } = true;

    /// <summary>ウィンドウを開いている間にクリップボードを調べ、コピーした項目を登録するボタンを出すか。</summary>
    public bool DetectClipboard { get; init; } = true;

    /// <summary>「よく使う」タブを出すか。</summary>
    public bool ShowFrequentTab { get; init; } = true;

    /// <summary>「履歴」タブを出すか。</summary>
    public bool ShowRecentTab { get; init; } = true;

    /// <summary>「カテゴリ」タブを出すか。</summary>
    public bool ShowCategoryTab { get; init; } = true;
}
