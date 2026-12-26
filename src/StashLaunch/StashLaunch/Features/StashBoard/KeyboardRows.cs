using StashLaunch.Shared.Interop;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// マスを <c>Alt</c> と一緒に押して起動するキー。
/// </summary>
/// <param name="VirtualKey">仮想キーコード。</param>
/// <param name="Label">キーに書いてある文字。</param>
public sealed record TileKey(int VirtualKey, string Label);

/// <summary>
/// マスを起動するのに使う、キーボードの文字の段。上の段から順に、左から並べる。
/// </summary>
/// <remarks>
/// キーは文字ではなく位置(スキャンコード)で決め、文字は Windows の今のキーボードの配列から取る。
/// 日本語の配列では 1 段目と 2 段目が 12 個、3 段目が 11 個になる。
/// </remarks>
public sealed class KeyboardRows
{
    /// <summary>1 段目(日本語と英語の配列で <c>Q</c> から始まる段)の、左から順のスキャンコード。</summary>
    private static readonly int[] FirstRow = [0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B];

    /// <summary>2 段目(<c>A</c> から始まる段)の、左から順のスキャンコード。</summary>
    private static readonly int[] SecondRow = [0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28];

    /// <summary>3 段目(<c>Z</c> から始まる段)の、左から順のスキャンコード。</summary>
    private static readonly int[] ThirdRow = [0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35];

    /// <summary>2 段目の右端のキーのスキャンコード。英語の配列では、同じスキャンコードのキーが 1 段目の右にある。</summary>
    private const int SecondRowEnd = 0x2B;

    /// <summary>3 段目の右端のキーのスキャンコード。日本語の配列などにだけあり、英語の配列には無い。</summary>
    private const int ThirdRowEnd = 0x73;

    /// <summary>段ごとのキー。文字を取れない位置は <see langword="null"/>。</summary>
    private readonly TileKey?[][] _rows;

    /// <summary>
    /// 段ごとのキーを指定して初期化する。
    /// </summary>
    /// <param name="rows">段ごとのキー。</param>
    private KeyboardRows(TileKey?[][] rows) => _rows = rows;

    /// <summary>キーの無い状態。配列を読むまでの間に使う。</summary>
    public static KeyboardRows Empty { get; } = new([]);

    /// <summary>
    /// Windows のキーボードの配列から読む。
    /// </summary>
    /// <param name="layout">キーボードの配列のハンドル。</param>
    /// <returns>段ごとのキー。</returns>
    public static KeyboardRows Read(nint layout) => Create(scanCode =>
    {
        var virtualKey = User32.MapVirtualKeyExW((uint)scanCode, User32.MAPVK_VSC_TO_VK_EX, layout);
        if (virtualKey == 0)
            return null;

        // MapVirtualKeyExW で文字に変えると、A〜Z のキーはキリル文字などの配列でも英字になるので使わない
        var characters = new char[8];
        var count = User32.ToUnicodeEx(virtualKey, (uint)scanCode, new byte[256], characters, characters.Length, User32.TOUNICODE_KEEP_STATE, layout);
        return LabelOf(characters, count) is { } label ? new((int)virtualKey, label) : null;
    });

    /// <summary>
    /// <see cref="User32.ToUnicodeEx"/> の結果から、キーに書いてある文字を求める。
    /// </summary>
    /// <param name="characters">受け取った文字。</param>
    /// <param name="count">戻り値。アラビア語の配列などでは、1 つのキーで 2 文字以上になることがある。続けて打つ文字に付く記号のキー(デッドキー)では負の値になる。</param>
    /// <returns>文字。文字のキーでなければ <see langword="null"/>。</returns>
    internal static string? LabelOf(char[] characters, int count)
    {
        // デッドキーでは、記号が先頭の 1 文字に入る
        var length = count < 0 ? 1 : Math.Min(count, characters.Length);
        return length == 0 || characters[0] <= ' ' ? null : new string(characters, 0, length).ToUpperInvariant();
    }

    /// <summary>
    /// スキャンコードからキーを求める方法を指定して作る。
    /// </summary>
    /// <param name="keyOf">スキャンコードの位置にあるキーを返す関数。文字のキーが無ければ <see langword="null"/>。</param>
    /// <returns>段ごとのキー。</returns>
    internal static KeyboardRows Create(Func<int, TileKey?> keyOf)
    {
        var second = SecondRow.Select(keyOf);
        var third = ThirdRow.Select(keyOf);

        // 3 段目の右端のキーがある配列では、もう 1 つのキーも 2 段目の右端にある
        if (keyOf(ThirdRowEnd) is { } last)
        {
            second = second.Append(keyOf(SecondRowEnd));
            third = third.Append(last);
        }

        return new([FirstRow.Select(keyOf).ToArray(), second.ToArray(), third.ToArray()]);
    }

    /// <summary>
    /// マスを起動するキーを返す。
    /// </summary>
    /// <param name="index">マスの位置(0 から)。</param>
    /// <param name="columns">グリッドの列の数。1 なら縦型のリストとみなし、2 段目(<c>A</c> から始まる段)だけを上から順に割り当てる。</param>
    /// <returns>キー。割り当てるキーが無ければ <see langword="null"/>。</returns>
    public TileKey? KeyAt(int index, int columns)
    {
        if (columns == 1)
            return _rows.ElementAtOrDefault(1)?.Where(key => key is not null).ElementAtOrDefault(index);

        var (row, column) = Math.DivRem(index, columns);
        return row < _rows.Length && column < _rows[row].Length ? _rows[row][column] : null;
    }

    /// <summary>
    /// マスの起動に使うキーかどうかを調べる。
    /// </summary>
    /// <param name="virtualKey">仮想キーコード。</param>
    /// <returns>使うキーなら <see langword="true"/>。</returns>
    public bool Contains(int virtualKey) => _rows.Any(row => row.Any(key => key?.VirtualKey == virtualKey));
}
