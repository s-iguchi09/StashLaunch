using StashLaunch.Features.StashBoard;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashTarget"/> のテスト。
/// </summary>
public class StashTargetTests
{
    /// <summary>http と https の URL は、ホスト名を表示名にする。</summary>
    [Theory]
    [InlineData("https://learn.microsoft.com/ja-jp/dotnet/", "learn.microsoft.com")]
    [InlineData("http://localhost:8080/", "localhost")]
    public void URL_はホスト名を表示名にする(string url, string expected)
    {
        StashTarget.TryClassify(url, out var kind, out var name).Should().BeTrue();

        kind.Should().Be(StashItemKind.Url);
        name.Should().Be(expected);
    }

    /// <summary>パスの書き方を、文字だけを見てそろえる。URL はそのまま返す。</summary>
    [Theory]
    [InlineData("C:/work/./x/../a/", @"C:\work\a")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData("C:/work/\uE000\uFF5E.txt", "C:\\work\\\uE000\uFF5E.txt")]
    [InlineData("//server/share/a~1/", @"\\server\share\a~1")]
    [InlineData("https://example.com/~a/", "https://example.com/~a/")]
    public void Normalize_書き方をそろえる(string target, string expected) => StashTarget.Normalize(target).Should().Be(expected);

    /// <summary>ネットワークの場所は、パスの形で見分ける。URL とこの PC のドライブは含めない。</summary>
    [Theory]
    [InlineData(StashItemKind.File, @"\\server\share\a.txt", true)]
    [InlineData(StashItemKind.File, "//server/share/a.txt", true)]
    [InlineData(StashItemKind.File, @"C:\a.txt", false)]
    [InlineData(StashItemKind.File, "C:/a.txt", false)]
    [InlineData(StashItemKind.Url, "https://example.com/", false)]
    public void IsRemote_ネットワークの場所を見分ける(StashItemKind kind, string target, bool expected) =>
        new StashItem(1, 1, kind, target, "a", 0).IsRemote.Should().Be(expected);

    /// <summary>フォルダを割り当てたドライブは、割り当て先で見分け、割り当てたドライブの種類は調べない(応答を待つことがあるため)。</summary>
    /// <param name="target">X ドライブの割り当て先。</param>
    /// <param name="expected">ネットワークの場所かどうか。</param>
    /// <param name="checkedRoot">種類を調べるドライブ。調べないときは <see langword="null"/>。</param>
    [Theory]
    [InlineData(@"\??\UNC\server\share", true, null)]
    [InlineData(@"\??\N:\folder", true, @"N:\")]
    [InlineData(@"\??\C:\folder", false, @"C:\")]
    [InlineData(@"\??\X:\folder", false, null)]
    [InlineData(@"\Device\HarddiskVolume3", false, @"X:\")]
    [InlineData(null, false, @"X:\")]
    public void IsRemotePath_割り当て先で見分ける(string? target, bool expected, string? checkedRoot)
    {
        var roots = new List<string>();

        StashItem.IsRemotePath(
            @"X:\a.txt",
            drive => drive == "X:" ? target : null,
            root =>
            {
                roots.Add(root);
                return root == @"N:\";
            }).Should().Be(expected);

        roots.Should().Equal(checkedRoot is null ? [] : [checkedRoot]);
    }

    /// <summary>登録できない文字列は断る。</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("相対\\パス.txt")]
    [InlineData("mailto:a@example.com")]
    public void 登録できない文字列は断る(string target)
    {
        StashTarget.TryClassify(target, out _, out _).Should().BeFalse();
    }

    /// <summary>ドライブのルートは、パスをそのまま表示名にする。</summary>
    [Fact]
    public void ドライブのルートはパスを表示名にする()
    {
        var root = System.IO.Path.GetPathRoot(Environment.SystemDirectory)!;

        StashTarget.TryClassify(root, out var kind, out var name).Should().BeTrue();

        kind.Should().Be(StashItemKind.Folder);
        name.Should().Be(root);
    }

    /// <summary>まだ無いファイルのパスも、ファイルとして登録できる。表示名は拡張子付きのファイル名。</summary>
    [Fact]
    public void ファイルは拡張子付きの名前にする()
    {
        StashTarget.TryClassify(@"C:\存在しない\報告書.xlsx", out var kind, out var name).Should().BeTrue();

        kind.Should().Be(StashItemKind.File);
        name.Should().Be("報告書.xlsx");
    }
}
