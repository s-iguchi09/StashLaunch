using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared;
using StashLaunch.ShellExtension;
using StashLaunch.Tests.Features.StashBoard;
using System.IO;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューに並べるタブの一覧のファイルのテスト。
/// </summary>
public class WriteContextMenuTabsCommandTests
{
    /// <summary>そのときのタブの一覧を並び順に書く。変わった後に送ると、新しい一覧になる。</summary>
    [Fact]
    public async Task Handle_そのときの一覧を並び順に書く()
    {
        using var context = new StashTestContext();
        using var directory = new TemporaryDirectory();
        var (handler, file) = CreateHandler(context, directory);

        await handler.HandleAsync(new(), default);
        TabListFile.Parse(File.ReadAllText(file)).Should().Equal(new TabEntry(1, "Stash"));

        var added = await context.Mediator.SendAsync(new AddTabCommand("仕事 📁"));
        await context.Mediator.SendAsync(new ReorderTabCommand(added.Id, 0));
        await handler.HandleAsync(new(), default);
        TabListFile.Parse(File.ReadAllText(file)).Should().Equal(new TabEntry(added.Id, "仕事 📁"), new TabEntry(1, "Stash"));
        Directory.GetFiles(directory.Path).Should().Equal(file);
    }

    /// <summary>右クリックメニューが読んでいる途中で書けなくても、読み終わるのを待って置き換える。</summary>
    [Fact]
    public async Task Handle_読まれている間は待って置き換える()
    {
        using var context = new StashTestContext();
        using var directory = new TemporaryDirectory();
        var (handler, file) = CreateHandler(context, directory);
        File.WriteAllText(file, "9\t古い\n");
        var reading = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        // 置き換える前のファイルができたら、書く側は置き換えを試している
        var writing = handler.HandleAsync(new(), default).AsTask();
        SpinWait.SpinUntil(() => File.Exists(file + ".tmp"), TimeSpan.FromSeconds(10)).Should().BeTrue();
        reading.Dispose();
        await writing;

        TabListFile.Parse(File.ReadAllText(file)).Should().Equal(new TabEntry(1, "Stash"));
        Directory.GetFiles(directory.Path).Should().Equal(file);
    }

    /// <summary>
    /// 一時フォルダに書くハンドラーを作る。
    /// </summary>
    /// <param name="context">データベースのあるテストの環境。</param>
    /// <param name="directory">一覧を書くフォルダ。</param>
    /// <returns>ハンドラーと、一覧のファイルのパス。</returns>
    private static (WriteContextMenuTabsCommandHandler Handler, string File) CreateHandler(StashTestContext context, TemporaryDirectory directory) =>
        (new(new AppPaths(directory.Path), context.Database, NullLogger<WriteContextMenuTabsCommandHandler>.Instance), Path.Combine(directory.Path, TabListFile.FileName));

    /// <summary>名前に改行やタブ文字があっても、ほかの行と混ざらない。</summary>
    [Fact]
    public void Format_名前の改行とタブ文字は空白にする()
    {
        TabListFile.Parse(TabListFile.Format([new(2, "a\nb\tc"), new(3, "d")])).Should().Equal(new TabEntry(2, "a b c"), new TabEntry(3, "d"));
    }

    /// <summary>形の正しくない行は捨て、残りを読む。</summary>
    [Fact]
    public void Parse_形の正しくない行は捨てる()
    {
        TabListFile.Parse("x\ty\n\n5\n6\t\n-1\tz\n8\t良い\n").Should().Equal(new TabEntry(8, "良い"));
    }
}
