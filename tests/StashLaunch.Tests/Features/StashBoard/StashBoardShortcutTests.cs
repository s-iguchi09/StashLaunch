using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.Settings;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using System.Windows.Input;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardViewModel"/> の、キーでマスを起動する操作のテスト。
/// </summary>
public class StashBoardShortcutTests
{
    /// <summary>項目のあるマスだけにキーを割り当て、押したキーのマスを起動する。空きのマスのキーでは何もしない。</summary>
    [Fact]
    public async Task LaunchByKey_押したキーのマスを起動する()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context, Observable.Return(true));
        var paths = await StashAsync(context, board, 8);
        board.ApplyKeyboard(KeyboardRowsTests.Create(KeyboardRowsTests.Japanese));

        LabelsOf(board).Should().Be("QWERTYAS----------");
        board.Tiles[7].ToolTip.Value.Should().Be(paths[7] + "\nAlt + S で開く");

        Execute(board.LaunchByKeyCommand, (int)'D');
        Execute(board.LaunchByKeyCommand, (int)'S');
        await WaitUntilAsync(() => context.Launcher.Launched.Count > 0);
        context.Launcher.Launched.Should().Equal(paths[7]);
    }

    /// <summary>配列を変えるとマスを作り直さずに文字を変え、列の数を変えると割り当て直す。</summary>
    [Fact]
    public async Task ApplyKeyboard_配列と列の数に合わせて割り当て直す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context, Observable.Return(true));
        await StashAsync(context, board, 5);
        var tile = board.Tiles[0];

        board.ApplyKeyboard(KeyboardRowsTests.Create(KeyboardRowsTests.Japanese));
        board.ApplyKeyboard(KeyboardRowsTests.Create(KeyboardRowsTests.Japanese.Replace('Q', 'a')));
        board.Tiles[0].Should().BeSameAs(tile);
        LabelsOf(board).Should().StartWith("aWERT-");

        board.ApplyLayout(new LayoutMetrics(4, 2, 88, 92, 1.0), showLabels: true);
        await WaitUntilAsync(() => board.Tiles.Count == 8);
        LabelsOf(board).Should().Be("aWERA---");
    }

    /// <summary>スタートメニューのアプリが並ぶ「カテゴリ」タブでも、見出しをまたいで行と段を合わせて割り当て、起動する。縦型のリストでは 2 段目だけを使う。</summary>
    [Fact]
    public async Task LaunchByKey_カテゴリのタブでも起動する()
    {
        using var context = new StashTestContext();
        context.Index.Replace(IndexerService.AppsSource, Enumerable.Range(1, 13)
            .Select(i => new IndexEntry(StashItemKind.App, $@"shell:AppsFolder\App{i:00}", $"App{i:00}", string.Empty))
            .ToList());
        using var board = CreateBoard(context, Observable.Return(true));
        await StashAsync(context, board, 1);
        board.ApplyKeyboard(KeyboardRowsTests.Create(KeyboardRowsTests.Japanese));

        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Category));
        await WaitUntilAsync(() => board.Groups.Count == 2);
        LabelsOf(board).Should().Be("QWERTYASDFGHZ-----------");
        Execute(board.LaunchByKeyCommand, (int)'S');
        await WaitUntilAsync(() => context.Launcher.Launched.Count > 0);
        context.Launcher.Launched.Should().Equal(@"shell:AppsFolder\App08");

        board.ApplyLayout(new LayoutMetrics(1, 12, 300, 52, 1.0, IsList: true), showLabels: true);
        await WaitUntilAsync(() => board.Tiles.Count == 14);
        LabelsOf(board).Should().Be("ASDFGHJKL;:]--");
        Execute(board.LaunchByKeyCommand, (int)'Q');
        Execute(board.LaunchByKeyCommand, (int)']');
        await WaitUntilAsync(() => context.Launcher.Launched.Count > 1);
        context.Launcher.Launched.Skip(1).Should().Equal(@"shell:AppsFolder\App12");
    }

    /// <summary>検索欄に文字があるときは、キーを受け取らない。</summary>
    [Fact]
    public void LaunchByKey_検索中は使えない()
    {
        using var context = new StashTestContext();
        using var canUseKeys = new ReactiveProperty<bool>(true);
        using var board = CreateBoard(context, canUseKeys);
        ((ICommand)board.LaunchByKeyCommand).CanExecute((int)'Q').Should().BeTrue();

        canUseKeys.Value = false;

        ((ICommand)board.LaunchByKeyCommand).CanExecute((int)'Q').Should().BeFalse();
    }

    /// <summary>
    /// グリッドを作る。この後の最初の <c>await</c> から、テストもグリッドも 1 つずつ順に動く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="canUseKeys">キーで操作してよいか。</param>
    /// <returns>グリッド。</returns>
    private static StashBoardViewModel CreateBoard(StashTestContext context, Observable<bool> canUseKeys)
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        return new(context.Mediator, canUseKeys, NullLogger<StashBoardViewModel>.Instance);
    }

    /// <summary>
    /// ファイルを作って登録し、読み込みを待つ。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="board">グリッド。</param>
    /// <param name="count">ファイルの数。</param>
    /// <returns>登録したファイルのパス(並び順)。</returns>
    private static async Task<List<string>> StashAsync(StashTestContext context, StashBoardViewModel board, int count)
    {
        await Task.Yield();
        var paths = Enumerable.Range(0, count).Select(i => context.CreateFile($"{i}.txt")).ToList();
        Execute(board.DropCommand, new StashDrop(0, paths, null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == count);
        return paths;
    }

    /// <summary>
    /// マスに出しているキーの文字を、位置の順につなぐ。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <returns>文字。キーの無いマスは <c>-</c>。</returns>
    private static string LabelsOf(StashBoardViewModel board) =>
        string.Concat(board.Tiles.Select(tile => tile.ShortcutKey.Value?.Label ?? "-"));

    /// <summary>
    /// コマンドを実行する。
    /// </summary>
    /// <param name="command">コマンド。</param>
    /// <param name="parameter">引数。</param>
    private static void Execute(ICommand command, object? parameter) => command.Execute(parameter);

    /// <summary>
    /// 条件が満たされるまで待つ。10 秒で打ち切る。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <returns>待ち終わり。</returns>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }

        await Task.Delay(30);
    }
}
