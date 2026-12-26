using StashLaunch.Features.AppIndexing;
using System.Diagnostics;
using System.IO;

namespace StashLaunch.Tests.Features.AppIndexing;

/// <summary>
/// <see cref="FolderScanner"/> のテスト。
/// </summary>
public sealed class FolderScannerTests : IDisposable
{
    /// <summary>一時フォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>作ったジャンクション。中身をたどって消さないよう、先に外す。</summary>
    private readonly List<string> _junctions = [];

    /// <summary>読めないフォルダがあっても、そこだけを飛ばして、ほかを読む。</summary>
    [Fact]
    public void Scan_読めない下のフォルダだけを飛ばす()
    {
        CreateFile("ok.txt");
        CreateLoop("ja", "jb");

        var (entries, truncated) = FolderScanner.Scan(_directory.Path, true, CancellationToken.None);

        entries.Select(entry => entry.Name).Should().Contain("ok.txt");
        truncated.Should().BeFalse();
    }

    /// <summary>上の階層を指すリンクは、項目としては残し、中はたどらない。</summary>
    [Fact]
    public void Scan_上の階層を指すリンクの中をたどらない()
    {
        CreateFile("a.txt");
        CreateFile(@"sub\b.txt");
        CreateJunction("up", _directory.Path);
        CreateJunction(@"sub\top", _directory.Path);

        NamesOf(_directory.Path).Should().Equal("a.txt", "b.txt", "sub", "top", "up");
    }

    /// <summary>ちょうど上限の件数なら打ち切ったことにせず、1 件でも超えたら打ち切ったことにする。</summary>
    /// <param name="count">ファイルの数。</param>
    /// <param name="expected">読む件数。</param>
    /// <param name="isTruncated">打ち切ったことになるかどうか。</param>
    [Theory]
    [InlineData(4, 4, false)]
    [InlineData(5, 5, false)]
    [InlineData(6, 5, true)]
    public void Scan_件数の境目(int count, int expected, bool isTruncated)
    {
        for (var i = 0; i < count; i++)
            CreateFile($"{i}.txt");

        var (entries, truncated) = FolderScanner.Scan(_directory.Path, true, CancellationToken.None, maxEntries: 5);

        entries.Should().HaveCount(expected);
        truncated.Should().Be(isTruncated);
    }

    /// <summary>決まった深さまで読み、それより下は読まない。</summary>
    [Fact]
    public void Scan_深さの境目()
    {
        string Nested(int depth) => Path.Combine([.. Enumerable.Repeat("d", depth), $"{depth}.txt"]);
        CreateFile(Nested(FolderScanner.MaxDepth));
        CreateFile(Nested(FolderScanner.MaxDepth + 1));

        NamesOf(_directory.Path).Should().Contain($"{FolderScanner.MaxDepth}.txt").And.NotContain($"{FolderScanner.MaxDepth + 1}.txt");
        FolderScanner.Scan(_directory.Path, false, CancellationToken.None).Entries.Select(entry => entry.Name).Should().Equal("d");
    }

    /// <summary>無いフォルダは空にし、取り消されたら途中でやめる。</summary>
    [Fact]
    public void Scan_無いフォルダと取り消し()
    {
        var file = CreateFile("a.txt");

        FolderScanner.Scan(Path.Combine(_directory.Path, "none"), true, CancellationToken.None).Entries.Should().BeEmpty();
        FolderScanner.Scan(file, true, CancellationToken.None).Entries.Should().BeEmpty();
        var canceled = () => FolderScanner.Scan(_directory.Path, true, new CancellationToken(true));
        canceled.Should().Throw<OperationCanceledException>();
    }

    /// <summary>読む場所の外を指すリンクの中は読む。同じ場所を指す 2 つ目のリンクの中は読まない。</summary>
    [Fact]
    public void Scan_外を指すリンクは一度だけたどる()
    {
        using var outside = new TemporaryDirectory();
        File.WriteAllText(Path.Combine(outside.Path, "x.txt"), string.Empty);
        CreateJunction("one", outside.Path);
        CreateJunction("two", outside.Path);

        NamesOf(_directory.Path).Should().Equal("one", "two", "x.txt");
    }

    /// <summary>先に下のフォルダを、後から上のフォルダを指すリンクがあっても、上のフォルダの残りを読み、下のフォルダは二度読まない。</summary>
    [Fact]
    public void Scan_もう読んだ場所の残りを読む()
    {
        using var outside = new TemporaryDirectory();
        var sub = Directory.CreateDirectory(Path.Combine(outside.Path, "sub")).FullName;
        File.WriteAllText(Path.Combine(sub, "x.txt"), string.Empty);
        File.WriteAllText(Path.Combine(outside.Path, "other.txt"), string.Empty);
        CreateJunction("a", sub);
        CreateJunction("b", outside.Path);

        NamesOf(_directory.Path).Should().Equal("a", "b", "other.txt", "sub", "x.txt");
    }

    /// <summary>壊れたリンクなどは飛ばし、装置の故障やネットワークの切断は飛ばさない。</summary>
    /// <param name="error">エラーの番号。</param>
    /// <param name="expected">飛ばしてよいかどうか。</param>
    [Theory]
    [InlineData(1921, true)]
    [InlineData(1392, true)]
    [InlineData(1117, false)]
    [InlineData(64, false)]
    [InlineData(21, false)]
    public void IsSkippable_飛ばしてよいエラー(int error, bool expected) => FolderScanner.IsSkippable(error).Should().Be(expected);

    /// <summary>ドライブの直下には、区切りを重ねない。</summary>
    [Theory]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:\a", @"C:\a\")]
    [InlineData(@"C:\a\", @"C:\a\")]
    public void WithSeparator_区切りを重ねない(string path, string expected) => FolderScanner.WithSeparator(path).Should().Be(expected);

    /// <summary>
    /// 一時フォルダと、ジャンクションを消す。
    /// </summary>
    public void Dispose()
    {
        foreach (var junction in _junctions)
            Directory.Delete(junction);
        _directory.Dispose();
    }

    /// <summary>
    /// 下の階層まで読み、名前の順に返す。
    /// </summary>
    /// <param name="root">読むフォルダ。</param>
    /// <returns>名前。</returns>
    private static List<string> NamesOf(string root) =>
        FolderScanner.Scan(root, true, CancellationToken.None).Entries.Select(entry => entry.Name).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// 空のファイルを、途中のフォルダごと作る。
    /// </summary>
    /// <param name="name">一時フォルダからの相対パス。</param>
    /// <returns>ファイルの絶対パス。</returns>
    private string CreateFile(string name)
    {
        var path = Path.Combine(_directory.Path, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    /// <summary>
    /// 互いを指す 2 つのジャンクションを作る。どちらも、開こうとすると失敗する。
    /// </summary>
    /// <param name="first">1 つ目の名前。</param>
    /// <param name="second">2 つ目の名前。</param>
    private void CreateLoop(string first, string second)
    {
        var target = Path.Combine(_directory.Path, second);
        Directory.CreateDirectory(target);
        CreateJunction(first, target);
        Directory.Delete(target);
        CreateJunction(second, Path.Combine(_directory.Path, first));
    }

    /// <summary>
    /// ジャンクションを作る。シンボリックリンクと違い、管理者の権限が要らない。
    /// </summary>
    /// <param name="name">一時フォルダからの相対パス。</param>
    /// <param name="target">指す先。</param>
    private void CreateJunction(string name, string target)
    {
        var link = Path.Combine(_directory.Path, name);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
        process.ExitCode.Should().Be(0);
        _junctions.Add(link);
    }
}
