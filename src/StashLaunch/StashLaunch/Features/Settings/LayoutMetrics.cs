using System.Windows;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 列数、行数、マスの大きさから、マスとウィンドウの大きさ(DIP)を決める。
/// 「中」の6列 × 3行が、これまでのウィンドウの大きさ(560 × 492)になるようにしている。
/// </summary>
/// <param name="Columns">列数。画面に収まるよう減らした後の値。</param>
/// <param name="Rows">行数。画面に収まるよう減らした後の値。</param>
/// <param name="CellWidth">マス1つ分の幅(余白を含む)。</param>
/// <param name="CellHeight">マス1つ分の高さ(余白を含む)。</param>
/// <param name="Scale">「中」に対するマスの倍率。アイコンと文字の大きさに使う。</param>
/// <param name="IsList">縦型のリストかどうか。リストでは列は1つで、1行に 1 項目を並べる。</param>
/// <param name="Capacity">自動のタブに出す項目の数。0 なら列の数 × 行の数。</param>
public sealed record LayoutMetrics(int Columns, int Rows, double CellWidth, double CellHeight, double Scale, bool IsList = false, int Capacity = 0)
{
    /// <summary>「よく使う」などの自動のタブに出す項目の数。縦型のリストでも、グリッドと同じ数を出す。</summary>
    public int ItemCapacity => Capacity > 0 ? Capacity : Columns * Rows;

    /// <summary>「中」の縦型のリストの、1行分の高さ(余白を含む)。</summary>
    public const double MediumListRowHeight = 52;

    /// <summary>「中」のマス1つ分の幅。</summary>
    public const double MediumCellWidth = 88;

    /// <summary>「中」のマス1つ分の高さ。</summary>
    public const double MediumCellHeight = 92;

    /// <summary>マスの並び以外の、ウィンドウの左右の幅(ウィンドウの余白)。</summary>
    public const double HorizontalChrome = 32;

    /// <summary>マスの並び以外の、ウィンドウの上下の高さ(検索欄、タブの帯、下の帯、ウィンドウの余白)。</summary>
    public const double VerticalChrome = 216;

    /// <summary>ウィンドウの幅。</summary>
    public double WindowWidth => Columns * CellWidth + HorizontalChrome;

    /// <summary>ウィンドウの高さ。</summary>
    public double WindowHeight => Rows * CellHeight + VerticalChrome;

    /// <summary>マスの高さ。上下の余白(2 ずつ)を除く。</summary>
    public double TileHeight => CellHeight - 4;

    /// <summary>アイコンの大きさ。</summary>
    public double IconSize => Math.Round(40 * Scale);

    /// <summary>アイコンを読み込むまでの仮の記号の大きさ。</summary>
    public double GlyphSize => Math.Round(32 * Scale);

    /// <summary>名前の文字の大きさ。小さいマスでも読めるよう、10 より小さくしない。</summary>
    public double LabelFontSize => Scale < 1 ? 10 : Scale > 1 ? 13 : 11;

    /// <summary>名前を出す高さの上限。小さいマスでは1行、ほかは2行まで。</summary>
    public double LabelMaxHeight => Scale < 1 ? 14 : Scale > 1 ? 36 : 32;

    /// <summary>縦型のリストのアイコンの大きさ。</summary>
    public double ListIconSize => Math.Round(28 * Scale);

    /// <summary>縦型のリストの名前の文字の大きさ。</summary>
    public double ListNameFontSize => Scale < 1 ? 12 : Scale > 1 ? 15 : 13;

    /// <summary>縦型のリストの、名前の下に出すメモやパスの文字の大きさ。</summary>
    public double ListDetailFontSize => Scale < 1 ? 10 : Scale > 1 ? 12 : 11;

    /// <summary>マスの中の余白。</summary>
    public Thickness ContentMargin => new(4, Math.Round(8 * Scale), 4, 4);

    /// <summary>
    /// マスの大きさの倍率を返す。
    /// </summary>
    /// <param name="size">マスの大きさ。</param>
    /// <returns>「中」に対する倍率。</returns>
    public static double ScaleOf(TileSize size) => size switch
    {
        TileSize.Small => 0.75,
        TileSize.Large => 1.25,
        _ => 1.0,
    };

    /// <summary>
    /// 設定から大きさを決める。画面の作業領域に収まらなければ、先に行を、次に列を減らす。
    /// 最小(3列 × 1行)でも収まらないときは、最小のままにする。
    /// </summary>
    /// <param name="settings">設定。</param>
    /// <param name="workArea">ウィンドウを開く画面の作業領域の大きさ(DIP)。</param>
    /// <returns>大きさ。</returns>
    public static LayoutMetrics From(AppSettings settings, Size workArea)
    {
        var scale = ScaleOf(settings.TileSize);
        if (settings.Layout == BoardLayout.List)
            return ListFrom(settings, workArea, scale);

        var cellWidth = Math.Round(MediumCellWidth * scale);
        var cellHeight = Math.Round(MediumCellHeight * scale);

        var rows = settings.Rows;
        while (rows > AppSettings.MinRows && rows * cellHeight + VerticalChrome > workArea.Height)
            rows--;

        var columns = settings.Columns;
        while (columns > AppSettings.MinColumns && columns * cellWidth + HorizontalChrome > workArea.Width)
            columns--;

        return new(columns, rows, cellWidth, cellHeight, scale);
    }

    /// <summary>
    /// 縦型のリストの大きさを決める。幅はグリッドの既定の列の数と同じにし、高さは設定の行の数のグリッドと同じにする。
    /// 画面に入りきらなければ行を減らし、幅を縮める。
    /// </summary>
    /// <param name="settings">設定。</param>
    /// <param name="workArea">ウィンドウを開く画面の作業領域の大きさ(DIP)。</param>
    /// <param name="scale">「中」に対する倍率。</param>
    /// <returns>大きさ。</returns>
    private static LayoutMetrics ListFrom(AppSettings settings, Size workArea, double scale)
    {
        var rowHeight = Math.Round(MediumListRowHeight * scale);
        var width = Math.Min(Math.Round(MediumCellWidth * AppSettings.DefaultColumns * scale), Math.Max(0, workArea.Width - HorizontalChrome));

        var rows = Math.Max(AppSettings.MinRows, (int)(settings.Rows * Math.Round(MediumCellHeight * scale) / rowHeight));
        while (rows > AppSettings.MinRows && rows * rowHeight + VerticalChrome > workArea.Height)
            rows--;

        return new(1, rows, width, rowHeight, scale, IsList: true, Capacity: settings.Columns * settings.Rows);
    }
}
