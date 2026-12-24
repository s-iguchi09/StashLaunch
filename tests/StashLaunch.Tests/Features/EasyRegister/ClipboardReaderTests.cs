using StashLaunch.Features.EasyRegister;
using StashLaunch.Features.StashBoard;
using System.Windows;

namespace StashLaunch.Tests.Features.EasyRegister;

/// <summary>
/// <see cref="ClipboardReader"/> の、データの読み取りのテスト。本物のクリップボードには触らない。
/// </summary>
public class ClipboardReaderTests
{
    /// <summary>エクスプローラーでコピーしたファイルは、コピーした後に消したものを除き、パスの書き方をそろえて読む。ネットワークの場所は、調べずに受け取る。</summary>
    [Fact]
    public void ReadTargets_コピーしたファイルを読む()
    {
        string[] files = [Environment.SystemDirectory, @"C:\消したフォルダ\a.txt", @"\\server\share\b.txt"];

        ClipboardReader.ReadTargets(new DataObject(DataFormats.FileDrop, files)).Should().Equal(files[0], files[2]);

        string[] variants = [files[0].Replace('\\', '/'), files[0] + @"\", "//server/share/b~1/"];
        ClipboardReader.ReadTargets(new DataObject(DataFormats.FileDrop, variants)).Should().Equal(files[0], files[0], @"\\server\share\b~1");
    }

    /// <summary>途中のリンクの先がネットワークの場所なら、その先を調べる前に見分ける。リンクが輪になっていても終わる。</summary>
    [Theory]
    [InlineData(@"C:\work\a.txt", false)]
    [InlineData(@"C:\", false)]
    [InlineData(@"\\server\share\a.txt", true)]
    [InlineData(@"C:\far\a.txt", true)]
    [InlineData("C:/far/a.txt", true)]
    [InlineData(@"C:\near\a.txt", false)]
    [InlineData(@"C:\near\up\a.txt", true)]
    [InlineData(@"C:\loop\a.txt", true)]
    public void ReachesNetwork_リンクの先を見分ける(string path, bool expected)
    {
        var links = new Dictionary<string, string>
        {
            [@"C:\far"] = @"\\server\share",
            [@"C:\near"] = @"C:\work",
            [@"C:\work\up"] = @"..\far",
            [@"C:\loop"] = @"C:\loop",
        };

        StashTarget.ReachesNetwork(path, link => links.GetValueOrDefault(System.IO.Path.GetFullPath(link))).Should().Be(expected);
    }

    /// <summary>文字列は、すべての行が、あるパスか URL のときだけ読む。引用符は外す。</summary>
    [Fact]
    public void ReadTargets_パスとURLの文字列を読む()
    {
        var folder = Environment.SystemDirectory;

        Read($"\"{folder}\"").Should().Equal(folder);
        Read(folder + @"\").Should().Equal(folder);
        Read(folder.Replace('\\', '/')).Should().Equal(folder);
        Read(@"C:\").Should().Equal(@"C:\");
        Read($"\"{folder}\"\r\nhttps://example.com/a\r\n").Should().Equal(folder, "https://example.com/a");
        Read(" https://example.com/ ").Should().Equal("https://example.com/");
    }

    /// <summary>登録できない文字列は読まない。ネットワークの場所は、接続しに行かないよう読まない。</summary>
    /// <param name="text">文字列。</param>
    [Theory]
    [InlineData("")]
    [InlineData("ただの文章")]
    [InlineData("notepad.exe")]
    [InlineData(@"C:\存在しないフォルダ\a.txt")]
    [InlineData(@"\\localhost\C$")]
    [InlineData("//localhost/C$")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData("file:///C:/Windows")]
    [InlineData("https://example.com/\r\nただの文章")]
    [InlineData("https://example.com/ を見てください")]
    public void ReadTargets_登録できない文字列は読まない(string text) => Read(text).Should().BeEmpty();

    /// <summary>
    /// 文字列をコピーしたときのデータを読む。
    /// </summary>
    /// <param name="text">文字列。</param>
    /// <returns>読んだ一覧。</returns>
    private static IReadOnlyList<string> Read(string text) => ClipboardReader.ReadTargets(new DataObject(DataFormats.UnicodeText, text));
}
