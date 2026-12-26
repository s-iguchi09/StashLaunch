using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="KeyboardRows"/> の、マスの位置とキーの対応のテスト。
/// </summary>
public class KeyboardRowsTests
{
    /// <summary>日本語の配列では、12 列のとき、1 行目と 2 行目がすべて、3 行目が 11 個目まで埋まる。</summary>
    [Fact]
    public void KeyAt_日本語の配列では3段目の右端のほかは12列が埋まる()
    {
        var keys = Create(Japanese);

        Labels(keys, 12, 0, 48).Should().Be("QWERTYUIOP@[ASDFGHJKL;:]ZXCVBNM,./\\" + new string('-', 13));
    }

    /// <summary>英語の配列では、右端の記号のキーが変わり、2 段目は 11 個、3 段目は 10 個になる。同じスキャンコードでも 1 段目の右にある \ は使わない。</summary>
    [Fact]
    public void KeyAt_英語の配列では右端のキーが減る()
    {
        var keys = Create(English);

        Labels(keys, 12, 0, 36).Should().Be("QWERTYUIOP[]ASDFGHJKL;'-ZXCVBNM,./--");
        keys.Contains('\\').Should().BeFalse();
    }

    /// <summary>列が少ないときは、段の左から列の数だけ使い、次の行は 1 つ下の段の左端から始める。</summary>
    [Fact]
    public void KeyAt_列が少ないときも行と段が合う() =>
        Labels(Create(Japanese), 6, 0, 24).Should().Be("QWERTYASDFGHZXCVBN------");

    /// <summary>縦型のリスト(1 列)では、2 段目だけを上から順に割り当てる。</summary>
    [Fact]
    public void KeyAt_縦型のリストでは2段目だけを割り当てる()
    {
        Labels(Create(Japanese), 1, 0, 14).Should().Be("ASDFGHJKL;:]--");
        Labels(Create(English), 1, 0, 14).Should().Be("ASDFGHJKL;'---");
    }

    /// <summary>文字の無い位置があっても、ほかのキーはずれない。</summary>
    [Fact]
    public void KeyAt_途中に文字が無くてもほかの位置はずれない()
    {
        var keys = Create(English.Replace("W", "-"));

        Labels(keys, 6, 0, 6).Should().Be("Q-ERTY");
    }

    /// <summary>配列を読むまでは、どのマスにもキーを割り当てない。</summary>
    [Fact]
    public void Empty_キーを割り当てない()
    {
        KeyboardRows.Empty.KeyAt(0, 6).Should().BeNull();
        KeyboardRows.Empty.KeyAt(0, 1).Should().BeNull();
        KeyboardRows.Empty.Contains('Q').Should().BeFalse();
    }

    /// <summary>Windows の配列から、位置に合う仮想キーコードと文字を読む。配列によらず成り立つよう、段の左端の文字から逆に引いたキーと比べる。</summary>
    /// <param name="index">段の左端のマスの位置。</param>
    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(24)]
    public void Read_Windowsの配列から読む(int index)
    {
        var layout = User32.GetKeyboardLayout(0);

        var key = KeyboardRows.Read(layout).KeyAt(index, 12)!;

        (VkKeyScanExW(key.Label[0], layout) & 0xFF).Should().Be(key.VirtualKey);
    }

    /// <summary>1 つのキーで打てる文字はすべて残し、文字の無いキーと空白や制御文字のキーは使わない。</summary>
    /// <param name="characters">受け取った文字。</param>
    /// <param name="count">文字の数。デッドキーでは負の値。</param>
    /// <param name="expected">キーに書いてある文字。</param>
    [Theory]
    [InlineData("q\0\0", 1, "Q")]
    [InlineData("\u0644\u0627\0", 2, "\u0644\u0627")]
    [InlineData("^\0\0", -1, "^")]
    [InlineData("abc", 3, "ABC")]
    [InlineData("abc", 4, "ABC")]
    [InlineData("q\0\0", 0, null)]
    [InlineData(" \0\0", 1, null)]
    [InlineData("\u001b\0\0", 1, null)]
    public void LabelOf_キーの文字をすべて残す(string characters, int count, string? expected) =>
        KeyboardRows.LabelOf(characters.ToCharArray(), count).Should().Be(expected);

    /// <summary>指定した配列で、文字を打つキーを返す。下位の 8 ビットが仮想キーコード。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanExW(char character, nint layout);

    /// <summary>スキャンコードの順(1 段目、2 段目と右端、3 段目と右端)に並べた、日本語の配列の文字。</summary>
    internal const string Japanese = "QWERTYUIOP@[ASDFGHJKL;:]ZXCVBNM,./\\";

    /// <summary>スキャンコードの順に並べた、英語の配列の文字。0x2B は 1 段目の右にある \ で、0x73 のキーは無い。</summary>
    private const string English = "QWERTYUIOP[]ASDFGHJKL;'\\ZXCVBNM,./-";

    /// <summary>
    /// 配列の文字から作る。仮想キーコードの代わりに文字のコードを使う。
    /// </summary>
    /// <param name="characters">スキャンコードの順に並べた文字。無い位置は <c>-</c>。</param>
    /// <returns>段ごとのキー。</returns>
    internal static KeyboardRows Create(string characters)
    {
        int[] scanCodes = [.. Enumerable.Range(0x10, 12), .. Enumerable.Range(0x1E, 11), 0x2B, .. Enumerable.Range(0x2C, 10), 0x73];
        return KeyboardRows.Create(scanCode => characters[Array.IndexOf(scanCodes, scanCode)] is var c && c == '-' ? null : new(c, c.ToString()));
    }

    /// <summary>
    /// マスに出す文字を、位置の順につなぐ。
    /// </summary>
    /// <param name="keys">段ごとのキー。</param>
    /// <param name="columns">列の数。</param>
    /// <param name="start">最初の位置。</param>
    /// <param name="count">つなぐ数。</param>
    /// <returns>文字。キーの無いマスは <c>-</c>。</returns>
    private static string Labels(KeyboardRows keys, int columns, int start, int count) =>
        string.Concat(Enumerable.Range(start, count).Select(i => keys.KeyAt(i, columns)?.Label ?? "-"));
}
