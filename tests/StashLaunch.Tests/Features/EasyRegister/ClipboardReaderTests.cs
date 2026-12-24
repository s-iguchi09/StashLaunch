using StashLaunch.Features.EasyRegister;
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

        ClipboardReader.ReadTargets(new DataObject(DataFormats.FileDrop, new[] { @"\\?\C:\消したフォルダ\a.txt", @"\\?\" + files[0] })).Should().Equal(@"\\?\" + files[0]);

        string[] variants = [files[0].Replace('\\', '/'), files[0] + @"\", "//server/share/b~1/"];
        ClipboardReader.ReadTargets(new DataObject(DataFormats.FileDrop, variants)).Should().Equal(files[0], files[0], @"\\server\share\b~1");
    }

    /// <summary>コピーした直後で中身を取れなければ読み直す。取れないままなら諦め、登録できないものがあるだけなら読み直さない。</summary>
    [Fact]
    public void ReadTargets_中身を取れなければ読み直す()
    {
        string[] files = [Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows)];
        var reads = 0;

        // 一覧を取れないときに、自動変換や文字列で先頭の 1 つだけが読めても、それで済ませない
        ClipboardReader.ReadTargets(() => ++reads < 3 ? new BusyDataObject(DataFormats.FileDrop, files[..1], files[0]) : new DataObject(DataFormats.FileDrop, files))
            .Should().Equal(files);
        reads.Should().Be(3);

        reads = 0;
        ClipboardReader.ReadTargets(() => ++reads > 0 ? new BusyDataObject(DataFormats.UnicodeText) : null).Should().BeEmpty();
        reads.Should().BeInRange(2, 10);

        reads = 0;
        ClipboardReader.ReadTargets(() => ++reads > 0 ? new DataObject(DataFormats.UnicodeText, "ただの文章") : null).Should().BeEmpty();
        reads.Should().Be(1);
    }

    /// <summary>長すぎる文字列は、URL の形でも読まない。</summary>
    [Fact]
    public void ReadTargets_長すぎる文字列は読まない()
    {
        const int maxLength = 32 * 1024;
        var url = "https://example.com/".PadRight(maxLength, 'a');

        ClipboardReader.ReadTargets(() => new DataObject(DataFormats.UnicodeText, url)).Should().Equal(url);
        ClipboardReader.ReadTargets(() => new DataObject(DataFormats.UnicodeText, url + "a")).Should().BeEmpty();
    }

    /// <summary>文字列は、すべての行が、あるパスか URL のときだけ読む。引用符は外す。</summary>
    [Fact]
    public void ReadTargets_パスとURLの文字列を読む()
    {
        var folder = Environment.SystemDirectory;

        Read($"\"{folder}\"").Should().Equal(folder);
        Read(folder + @"\").Should().Equal(folder);
        Read(folder.Replace('\\', '/')).Should().Equal(folder);
        var root = System.IO.Path.GetPathRoot(folder)!;
        Read(root).Should().Equal(root);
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
