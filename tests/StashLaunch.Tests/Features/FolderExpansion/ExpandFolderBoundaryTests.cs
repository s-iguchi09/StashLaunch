using StashLaunch.Features.FolderExpansion;
using StashLaunch.Features.StashBoard;
using System.IO;

namespace StashLaunch.Tests.Features.FolderExpansion;

/// <summary>
/// <see cref="ExpandFolderQueryHandler"/> の、件数の境目と特別なフォルダのテスト。
/// </summary>
public sealed class ExpandFolderBoundaryTests : IDisposable
{
    /// <summary>一時フォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>ちょうど上限なら打ち切ったことにせず、1 件でも超えたら打ち切ったことにする。</summary>
    /// <param name="folders">フォルダの数。</param>
    /// <param name="files">ファイルの数。</param>
    /// <param name="count">返る件数。</param>
    /// <param name="isTruncated">打ち切ったことになるかどうか。</param>
    [Theory]
    [InlineData(0, 0, 0, false)]
    [InlineData(0, 300, 300, false)]
    [InlineData(0, 301, 300, true)]
    [InlineData(300, 0, 300, false)]
    [InlineData(300, 1, 300, true)]
    [InlineData(301, 0, 300, true)]
    public async Task 件数の境目(int folders, int files, int count, bool isTruncated)
    {
        for (var i = 0; i < folders; i++)
            Directory.CreateDirectory(Path.Combine(_directory.Path, $"d{i}"));
        for (var i = 0; i < files; i++)
            File.WriteAllText(Path.Combine(_directory.Path, $"f{i}.txt"), string.Empty);

        var contents = await ReadAsync(_directory.Path);

        contents.Entries.Should().HaveCount(count);
        contents.Entries.Count(entry => entry.Kind == StashItemKind.Folder).Should().Be(Math.Min(folders, count));
        contents.IsTruncated.Should().Be(isTruncated);
        contents.Error.Should().BeEmpty();
    }

    /// <summary>隠しファイルとシステムのフォルダは並べない。260 文字を超えるパスは並べる。</summary>
    [Fact]
    public async Task 隠しファイルを除き長いパスも読む()
    {
        var deep = Directory.CreateDirectory(Path.Combine(_directory.Path, new string('a', 120), new string('b', 120))).FullName;
        var file = Path.Combine(deep, new string('c', 60) + ".txt");
        File.WriteAllText(file, string.Empty);
        var hidden = Path.Combine(deep, "hidden.txt");
        File.WriteAllText(hidden, string.Empty);
        File.SetAttributes(hidden, FileAttributes.Hidden);
        var system = Directory.CreateDirectory(Path.Combine(deep, "system"));
        system.Attributes |= FileAttributes.System;

        var contents = await ReadAsync(deep);

        file.Length.Should().BeGreaterThan(260);
        contents.Entries.Select(entry => entry.Path).Should().Equal(file);
    }

    /// <summary>フォルダではなくファイルを渡されたら、開けなかったことにする。取り消したときは、開けなかったことにはしない。</summary>
    [Fact]
    public async Task ファイルや取り消しを見分ける()
    {
        var file = Path.Combine(_directory.Path, "a.txt");
        File.WriteAllText(file, string.Empty);

        var canceled = async () => await new ExpandFolderQueryHandler().HandleAsync(new(_directory.Path), new CancellationToken(true));

        (await ReadAsync(file)).Error.Should().Be("フォルダを開けませんでした。");
        await canceled.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>
    /// 一時フォルダを消す。
    /// </summary>
    public void Dispose() => _directory.Dispose();

    /// <summary>
    /// フォルダの中身を読む。
    /// </summary>
    /// <param name="folder">フォルダ。</param>
    /// <returns>中身。</returns>
    private static async Task<FolderContents> ReadAsync(string folder) =>
        await new ExpandFolderQueryHandler().HandleAsync(new(folder), CancellationToken.None);
}
