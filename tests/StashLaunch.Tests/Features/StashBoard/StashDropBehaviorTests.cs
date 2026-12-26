using StashLaunch.Features.StashBoard;
using StashLaunch.Shared;
using System.IO;
using System.Text;
using System.Windows;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashDropBehavior"/> の、ほかのアプリから落とされたデータの読み取りのテスト。
/// </summary>
public class StashDropBehaviorTests
{
    /// <summary>ブラウザの URL の形式からは、http か https のものだけを読む。</summary>
    [Theory]
    [InlineData("https://example.com/\0\0", "https://example.com/")]
    [InlineData("file:///C:/Windows/system32/cmd.exe", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData(@"\\server\share\a.exe", null)]
    public async Task ReadTargets_ウェブのURLだけを読む(string text, string? expected) =>
        (await ReadAsync(data => data.SetData(StashDropBehavior.UrlFormat, new MemoryStream(Encoding.Unicode.GetBytes(text)))))
            .Should().Equal(expected is null ? [] : [expected]);

    /// <summary>文字列からは、全体が 1 つの URL のときだけ読む。</summary>
    [Theory]
    [InlineData(" https://example.com/a ", "https://example.com/a")]
    [InlineData("https://example.com/ を見て", null)]
    [InlineData("https://example.com/a\r\nhttps://example.com/b", null)]
    [InlineData(@"C:\Windows\notepad.exe", null)]
    [InlineData("", null)]
    public async Task ReadTargets_文章は読まない(string text, string? expected) =>
        (await ReadAsync(data => data.SetData(DataFormats.UnicodeText, text))).Should().Equal(expected is null ? [] : [expected]);

    /// <summary>ファイルと URL の両方があれば、ファイルを読む。</summary>
    [Fact]
    public async Task ReadTargets_ファイルを先に読む() =>
        (await ReadAsync(data =>
        {
            data.SetData(DataFormats.FileDrop, new[] { @"C:\a.txt", @"C:\b" });
            data.SetData(DataFormats.UnicodeText, "https://example.com/");
        })).Should().Equal(@"C:\a.txt", @"C:\b");

    /// <summary>ドラッグしている項目が無いのに届いた項目の形式は、ほかのアプリがまねたものとして受け付けない。受け付けられない形式も断る。</summary>
    [Fact]
    public async Task GetEffect_まねた形式と知らない形式を断る()
    {
        using var worker = new StaWorker("Test");

        (await worker.RunAsync(() => StashDropBehavior.IsOwnDrag(new DataObject(StashDropBehavior.ItemFormat, "5")))).Should().BeFalse();
        (await worker.RunAsync(() => StashDropBehavior.GetEffect(new DataObject(StashDropBehavior.ItemFormat, "5")))).Should().Be(DragDropEffects.None);
        (await worker.RunAsync(() => StashDropBehavior.GetEffect(new DataObject("Unknown", "x")))).Should().Be(DragDropEffects.None);
        (await worker.RunAsync(() => StashDropBehavior.GetEffect(new DataObject(DataFormats.UnicodeText, "x")))).Should().Be(DragDropEffects.Link);
    }

    /// <summary>
    /// データを作って読む。STA のスレッドで行う。
    /// </summary>
    /// <param name="fill">データを入れる処理。</param>
    /// <returns>読んだ対象。</returns>
    private static async Task<IReadOnlyList<string>> ReadAsync(Action<DataObject> fill)
    {
        using var worker = new StaWorker("Test");
        return await worker.RunAsync(() =>
        {
            var data = new DataObject();
            fill(data);
            return StashDropBehavior.ReadTargets(data);
        });
    }
}
