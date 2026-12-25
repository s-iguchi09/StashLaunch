using System.Globalization;
using System.IO;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューに並べるタブ。
/// </summary>
/// <param name="Id">タブの ID。</param>
/// <param name="Name">タブの名前。</param>
public sealed record TabEntry(long Id, string Name);

/// <summary>
/// 右クリックメニューに並べるタブの一覧のファイル。本体が書き、右クリックメニューの DLL が読む。
/// </summary>
/// <remarks>
/// DLL はメニューを出すたびに読むので、データベースは開かず、本体が書いておいた小さなファイルを読む。1 行に 1 つ、ID と名前をタブ文字で区切って書く。
/// 本体は自分のデータの置き場所に書く。DLL は、置き場所を変えていない本体へ送るので、既定の置き場所(%AppData%\StashLaunch)のものを読む。
/// </remarks>
internal static class TabListFile
{
    /// <summary>ファイルの名前。</summary>
    public const string FileName = "contextmenu-tabs.txt";

    /// <summary>
    /// 既定のデータの置き場所から、タブの一覧を読む。
    /// </summary>
    /// <returns>並び順のタブ。読めなければ空。</returns>
    public static IReadOnlyList<TabEntry> Read()
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StashLaunch", FileName);

            // 読んでいる間も、本体が新しいファイルに置き換えられるようにする
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// タブの一覧を、ファイルに書く形にする。名前の中の改行やタブ文字は、区切りと取り違えないよう空白にする。
    /// </summary>
    /// <param name="tabs">並び順のタブ。</param>
    /// <returns>ファイルの内容。</returns>
    public static string Format(IEnumerable<TabEntry> tabs) =>
        string.Concat(tabs.Select(tab =>
            $"{tab.Id.ToString(CultureInfo.InvariantCulture)}\t{string.Concat(tab.Name.Select(c => char.IsControl(c) ? ' ' : c))}\n"));

    /// <summary>
    /// ファイルの内容をタブの一覧に戻す。形の正しくない行は捨てる。
    /// </summary>
    /// <param name="text">ファイルの内容。</param>
    /// <returns>並び順のタブ。</returns>
    public static IReadOnlyList<TabEntry> Parse(string text)
    {
        var tabs = new List<TabEntry>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf('\t');
            if (separator > 0
                && separator < line.Length - 1
                && long.TryParse(line.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                tabs.Add(new(id, line[(separator + 1)..]));
        }

        return tabs;
    }
}
