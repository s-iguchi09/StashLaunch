using StashLaunch.Features.StashBoard;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="PathInspector"/> の、ネットワークの場所の見分け方のテスト。
/// </summary>
public class PathInspectorTests
{
    /// <summary>テストで使うリンクと、その先。先の形は、Windows から読んだときと同じにする。</summary>
    private static readonly Dictionary<string, string> Links = new(StringComparer.OrdinalIgnoreCase)
    {
        [@"C:\far"] = @"\??\UNC\server\share",
        [@"C:\near"] = @"\??\C:\work\deep",
        [@"C:\work\deep\up"] = @"..\..\far",
        [@"C:\root"] = @"\work",
        [@"C:\loop"] = @"\??\C:\loop",
        [@"C:\disk"] = @"\??\Volume{01234567-89ab-cdef-0123-456789abcdef}\",
        [@"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\far"] = @"\??\UNC\server\share",
        [@"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\data\up"] = @"..\far",
        [@"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\data\root"] = @"\data",
        [@"C:\volume"] = @"\??\Volume{01234567-89ab-cdef-0123-456789abcdef}\far",
        [@"C:\back"] = @"\??\Volume{01234567-89ab-cdef-0123-456789abcdef}\data",
        [@"C:\unc"] = @"\??\unc\server\share",
        [@"V:\"] = @"\??\C:\far",
        [@"W:\"] = @"\??\UNC\server\share",
        [@"X:\"] = @"\??\C:\work",
        [@"Y:\"] = @"\??\Volume{01234567-89ab-cdef-0123-456789abcdef}\data",
        [@"C:\alias"] = @"Volume{local}\remote",
        [@"C:\Volume{local}\remote"] = @"\??\UNC\server\share",
        [@"C:\folder"] = @"Volume{01234567-89ab-cdef-0123-456789abcdef}\remote",
        [@"C:\Volume{01234567-89ab-cdef-0123-456789abcdef}\remote"] = @"\??\UNC\server\share",
        [@"C:\mup"] = @"\??\GLOBALROOT\Device\Mup\server\share",
        [@"C:\global"] = @"\??\Global\UNC\server\share",
        [@"C:\relative"] = @"GLOBALROOT\work",
        [@"Z:\"] = @"\??\C:",
    };

    /// <summary>途中のリンクの先がネットワークの場所かを見分ける。リンクが輪になっていても終わる。</summary>
    /// <param name="path">調べるパス。</param>
    /// <param name="expected">ネットワークへ接続するかどうか。</param>
    [Theory]
    [InlineData(@"C:\", false)]
    [InlineData(@"C:\work\a.txt", false)]
    [InlineData(@"\\server\share\a.txt", true)]
    [InlineData(@"C:\far", false)]
    [InlineData(@"C:\far\a.txt", true)]
    [InlineData("C:/FAR/a.txt", true)]
    [InlineData(@"C:\far\..\a.txt", false)]
    [InlineData(@"C:\near\a.txt", false)]
    [InlineData(@"C:\near\up\a.txt", true)]
    [InlineData(@"C:\near\..\far\a.txt", true)]
    [InlineData(@"C:\root\a.txt", false)]
    [InlineData(@"C:\root\deep\up\a.txt", true)]
    [InlineData(@"C:\loop\a.txt", true)]
    [InlineData(@"C:\disk\a.txt", false)]
    [InlineData(@"C:\disk\far\a.txt", true)]
    [InlineData(@"C:\unc\a.txt", true)]
    [InlineData(@"C:\alias\a.txt", true)]
    [InlineData(@"V:\", true)]
    [InlineData(@"V:\a.txt", true)]
    [InlineData(@"W:\a.txt", true)]
    [InlineData(@"X:\a.txt", false)]
    [InlineData(@"X:\deep\up\a.txt", true)]
    [InlineData(@"Y:\a.txt", false)]
    [InlineData(@"Y:\up\a.txt", true)]
    [InlineData(@"Y:\root\a.txt", false)]
    [InlineData(@"Y:\root\up\a.txt", true)]
    [InlineData(@"C:\volume\a.txt", true)]
    [InlineData(@"C:\folder\a.txt", true)]
    [InlineData(@"C:\mup\a.txt", true)]
    [InlineData(@"C:\global\a.txt", true)]
    [InlineData(@"C:\relative\a.txt", false)]
    [InlineData(@"Z:\work\a.txt", false)]
    [InlineData(@"Z:\far\a.txt", true)]
    [InlineData(@"C:\back\a.txt", false)]
    [InlineData(@"C:\back\up\a.txt", true)]
    [InlineData(@"\\?\V:\a.txt", true)]
    [InlineData(@"\\?\X:\a.txt", false)]
    [InlineData(@"\\server\share", true)]
    public void ReachesNetwork_リンクの先を見分ける(string path, bool expected) =>
        new PathInspector(Links.GetValueOrDefault).ReachesNetwork(path).Should().Be(expected);

    /// <summary>同じフォルダのものをいくつ調べても、リンクは 1 回だけ読む。</summary>
    [Fact]
    public void ReachesNetwork_読んだリンクを覚えておく()
    {
        var reads = new List<string>();
        var paths = new PathInspector(path =>
        {
            reads.Add(path);
            return null;
        });

        paths.ReachesNetwork(@"C:\work\deep\a.txt");
        paths.ReachesNetwork(@"C:\work\deep\b.txt");

        // サーバーの場所は、読みに行くだけで接続するので、リンクかどうかも調べない
        paths.ReachesNetwork(@"\\server\share\deep\a.txt");
        paths.ReachesNetwork(@"\\?\UNC\server\share\a.txt");

        reads.Should().Equal(@"C:\", @"C:\work", @"C:\work\deep");
    }

    /// <summary>パスの書き方をそろえる。URL はそのまま返し、ネットワークの場所の短い名前は直さない。</summary>
    [Fact]
    public void Normalize_書き方をそろえる()
    {
        var paths = new PathInspector(Links.GetValueOrDefault);

        paths.Normalize("C:/work/./x/../a/").Should().Be(@"C:\work\a");
        paths.Normalize(@"C:\").Should().Be(@"C:\");
        paths.Normalize("C:/work/\uE000\uFF5E.txt").Should().Be("C:\\work\\\uE000\uFF5E.txt", "外字や全角の波線も、名前に使えるため");
        paths.Normalize("//server/share/a~1/").Should().Be(@"\\server\share\a~1");
        paths.Normalize("C:/far/a~1/").Should().Be(@"C:\far\a~1");
        paths.Normalize("https://example.com/~a/").Should().Be("https://example.com/~a/");
    }
}
