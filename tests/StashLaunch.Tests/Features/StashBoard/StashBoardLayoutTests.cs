using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using System.Windows.Input;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardViewModel"/> の、設定で変わる表示(列と行の数、自動のタブ、初期のタブ)のテスト。
/// </summary>
public class StashBoardLayoutTests
{
    /// <summary>列と行の数を変えると、マスを作り直し、上下の矢印で動かす量も変わる。</summary>
    [Fact]
    public async Task ApplyLayout_列と行の数に合わせてマスを作り直す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        var paths = Enumerable.Range(0, 5).Select(i => context.CreateFile($"{i}.txt")).ToList();
        Execute(board.DropCommand, new StashDrop(0, paths, null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 5);

        board.ApplyLayout(new LayoutMetrics(4, 2, 66, 69, 0.75), showLabels: false);
        await WaitUntilAsync(() => board.Tiles.Count == 8);

        board.Columns.Should().Be(4);
        board.ShowLabels.Value.Should().BeFalse();
        board.Tiles.Count(t => !t.IsEmpty).Should().Be(5);
        Execute(board.MoveSelectionCommand, 1);
        Execute(board.MoveSelectionRowCommand, 1);
        board.SelectedIndex.Value.Should().Be(4);
    }

    /// <summary>メモを書いて確定すると保存し、名前の下に出す。Esc でやめたときは保存しない。</summary>
    [Fact]
    public async Task CommitMemo_メモを保存して名前の下に出す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        var path = context.CreateFile("a.txt");
        Execute(board.DropCommand, new StashDrop(0, [path], null));
        await WaitUntilAsync(() => board.Tiles.Any(t => !t.IsEmpty));
        var tile = board.Tiles.First(t => !t.IsEmpty);
        tile.Detail.Should().Be(path);

        Execute(board.BeginMemoCommand, tile);
        tile.IsEditingMemo.Value.Should().BeTrue();
        tile.EditingMemo.Value = "  毎朝開く\r\n資料  ";
        Execute(board.CommitMemoCommand, tile);
        await WaitUntilAsync(() => board.Tiles.FirstOrDefault(t => !t.IsEmpty)?.Item?.Memo == "毎朝開く 資料");

        var saved = board.Tiles.First(t => !t.IsEmpty);
        saved.Detail.Should().Be("毎朝開く 資料");
        Execute(board.BeginMemoCommand, saved);
        saved.EditingMemo.Value = "消える";
        Execute(board.CancelMemoCommand, saved);
        Execute(board.CommitMemoCommand, saved);
        await Task.Delay(100);
        saved.IsEditingMemo.Value.Should().BeFalse();
        board.Tiles.First(t => !t.IsEmpty).Item!.Memo.Should().Be("毎朝開く 資料");
    }

    /// <summary>大きさだけが変わったときは、マスを作り直さない。</summary>
    [Fact]
    public async Task ApplyLayout_大きさだけなら作り直さない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        var tiles = board.Tiles.ToList();

        board.ApplyLayout(new LayoutMetrics(board.Columns, board.VisibleRows, 110, 115, 1.25), showLabels: true);
        await Task.Delay(100);

        board.Tiles.Should().Equal(tiles);
        board.Layout.Value.Scale.Should().Be(1.25);
    }

    /// <summary>出さない自動のタブは見出しから外し、開いていたら最初のタブに戻す。</summary>
    [Fact]
    public async Task ApplyAutoTabs_出さないタブを外す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Recent));
        await WaitUntilAsync(() => board.CurrentTab.Value.Kind == TabKind.Recent);

        board.ApplyAutoTabs(frequent: true, recent: false, category: false);
        await WaitUntilAsync(() => board.Tabs.Count == 2);

        board.Tabs.Select(t => t.Kind).Should().Equal(TabKind.Manual, TabKind.Frequent);
        board.CurrentTab.Value.Kind.Should().Be(TabKind.Manual);
    }

    /// <summary>隠すときに、初期のタブへ切り替えておく。「前回開いていたタブ」なら切り替えない。</summary>
    [Theory]
    [InlineData(InitialTab.FirstTab, TabKind.Manual)]
    [InlineData(InitialTab.Frequent, TabKind.Frequent)]
    [InlineData(InitialTab.LastOpened, TabKind.Category)]
    public async Task Reset_初期のタブへ切り替える(InitialTab initial, TabKind expected)
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        board.InitialTab = initial;
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Category));

        board.Reset();
        var kind = board.CurrentTab.Value.Kind;

        // 切り替えた後の読み込みが終わってから、一時フォルダを消す
        await board.LoadAsync();
        await Task.Delay(200);
        kind.Should().Be(expected);
    }

    /// <summary>起動して初めて読み込むときも、初期のタブを開く。</summary>
    [Fact]
    public async Task LoadAsync_初めの読み込みで初期のタブを開く()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        board.InitialTab = InitialTab.Frequent;

        await board.LoadAsync();

        board.CurrentTab.Value.Kind.Should().Be(TabKind.Frequent);
        board.Tabs.Where(t => t.IsSelected.Value).Select(t => t.Kind).Should().Equal(TabKind.Frequent);
    }

    /// <summary>開いていた自動のタブを隠してから出し直しても、選んだ印は開いているタブだけに付く。</summary>
    [Fact]
    public async Task ApplyAutoTabs_出し直したタブに選んだ印を残さない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Recent));
        await WaitUntilAsync(() => board.CurrentTab.Value.Kind == TabKind.Recent);

        board.ApplyAutoTabs(frequent: true, recent: false, category: true);
        await WaitUntilAsync(() => board.Tabs.Count == 3);
        board.ApplyAutoTabs(frequent: true, recent: true, category: true);
        await WaitUntilAsync(() => board.Tabs.Count == 4);

        board.Tabs.Where(t => t.IsSelected.Value).Select(t => t.Kind).Should().Equal(TabKind.Manual);
    }

    /// <summary>別の項目のメモを保存した後の読み直しでも、書いている途中のメモは残す。</summary>
    [Fact]
    public async Task CommitMemo_書いている途中の別のメモを残す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        Execute(board.DropCommand, new StashDrop(0, [context.CreateFile("a.txt"), context.CreateFile("b.txt")], null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2);
        var first = board.Tiles[0];
        Execute(board.BeginMemoCommand, first);
        first.EditingMemo.Value = "A";
        Execute(board.CommitMemoCommand, first);

        // 保存の後の読み直しより先に、別の項目のメモを書き始める
        var second = board.Tiles[1];
        Execute(board.BeginMemoCommand, second);
        second.EditingMemo.Value = "途中";
        await WaitUntilAsync(() => board.Tiles[0].Item?.Memo == "A");

        var editing = board.Tiles.Single(t => t.IsEditingMemo.Value);
        editing.Item!.Id.Should().Be(second.Item!.Id);
        editing.EditingMemo.Value.Should().Be("途中");
        editing.KeepsMemoSelection.Value.Should().BeTrue("書いている途中の文を全体選択して、次の入力で消さないため");

        // やめてから改めて書き始めるときは、いつもどおり全体を選ぶ
        Execute(board.CancelMemoCommand, editing);
        Execute(board.BeginMemoCommand, editing);
        editing.KeepsMemoSelection.Value.Should().BeFalse();
    }

    /// <summary>隠している間に「よく使う」を出し直して初期のタブにしたら、読み込みの後に「よく使う」を開いておく。</summary>
    [Fact]
    public async Task ApplyInitialTab_出し直した自動のタブを開く()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        board.ApplyAutoTabs(frequent: false, recent: true, category: true);
        await board.LoadAsync();
        board.InitialTab = InitialTab.Frequent;

        board.ApplyAutoTabs(frequent: true, recent: true, category: true);
        board.ApplyInitialTab();
        await WaitUntilAsync(() => board.CurrentTab.Value.Kind == TabKind.Frequent);

        board.Tabs.Where(t => t.IsSelected.Value).Select(t => t.Kind).Should().Equal(TabKind.Frequent);
    }

    /// <summary>初期のタブの選び直しを待っている間に利用者がタブを選んだら、その選択を残す。</summary>
    [Fact]
    public async Task ApplyInitialTab_待つ間に選んだタブを残す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        board.ApplyAutoTabs(frequent: false, recent: true, category: true);
        await board.LoadAsync();
        board.InitialTab = InitialTab.Frequent;

        // 見出しを読み直す前に、ウィンドウを開いて「履歴」を選ぶ
        board.ApplyAutoTabs(frequent: true, recent: true, category: true);
        board.ApplyInitialTab();
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Recent));
        await WaitUntilAsync(() => board.Tabs.Count == 4);
        await board.LoadAsync();
        await Task.Delay(200);

        board.CurrentTab.Value.Kind.Should().Be(TabKind.Recent);
    }

    /// <summary>初期のタブの選び直しを待っている間に、開いているタブを選び直したときも、その選択を残す。</summary>
    [Fact]
    public async Task ApplyInitialTab_待つ間に開いているタブを選び直したら残す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        board.ApplyAutoTabs(frequent: false, recent: true, category: true);
        await board.LoadAsync();
        board.InitialTab = InitialTab.Frequent;

        // 「よく使う」がまだ見出しにないので、いったん先頭のタブが開く。それを選び直す
        board.ApplyAutoTabs(frequent: true, recent: true, category: true);
        board.ApplyInitialTab();
        Execute(board.SelectTabCommand, board.CurrentTab.Value);
        await WaitUntilAsync(() => board.Tabs.Count == 4 && board.IsIdle);

        board.CurrentTab.Value.Kind.Should().Be(TabKind.Manual);
    }

    /// <summary>初めの読み込みが終わる前に選んだタブは、初期のタブで上書きしない。</summary>
    [Fact]
    public async Task LoadAsync_初めの読み込みの前に選んだタブを残す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        board.InitialTab = InitialTab.FirstTab;
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Recent));
        await Task.Yield();

        await board.LoadAsync();
        await WaitUntilAsync(() => board.IsIdle);

        board.CurrentTab.Value.Kind.Should().Be(TabKind.Recent);
    }

    /// <summary>保存を待つ間に同じ項目のメモを書き直すときは、確定したメモから書き始める。</summary>
    [Fact]
    public async Task BeginMemo_保存を待つ間は確定したメモから書き始める()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        Execute(board.DropCommand, new StashDrop(0, [context.CreateFile("a.txt")], null));
        await WaitUntilAsync(() => board.Tiles.Any(t => !t.IsEmpty) && board.IsIdle);
        var tile = board.Tiles[0];

        Execute(board.BeginMemoCommand, tile);
        tile.EditingMemo.Value = "A";
        Execute(board.CommitMemoCommand, tile);
        Execute(board.BeginMemoCommand, tile);

        tile.EditingMemo.Value.Should().Be("A");
        Execute(board.CancelMemoCommand, tile);
        await WaitUntilAsync(() => board.IsIdle);
    }

    /// <summary>保存の前に同じ項目のメモを開き直して元に戻したら、最後に確定した値を残す。</summary>
    [Fact]
    public async Task CommitMemo_保存の前に元へ戻した値を残す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        await board.LoadAsync();
        Execute(board.DropCommand, new StashDrop(0, [context.CreateFile("a.txt")], null));
        await WaitUntilAsync(() => board.Tiles.Any(t => !t.IsEmpty) && board.IsIdle);
        var tile = board.Tiles[0];

        // データベースにだけ初めのメモを書き、表示のメモは空のままにする。どちらの確定も書き込まなければ、初めのメモが残る
        await context.Mediator.SendAsync(new SetItemMemoCommand(tile.Item!.Id, "初め"));

        Execute(board.BeginMemoCommand, tile);
        tile.EditingMemo.Value = "A";
        Execute(board.CommitMemoCommand, tile);
        Execute(board.BeginMemoCommand, tile);
        tile.EditingMemo.Value = string.Empty;
        Execute(board.CommitMemoCommand, tile);
        await WaitUntilAsync(() => board.IsIdle);

        var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(StashLaunch.Shared.Persistence.StashDatabase.DefaultTabId));
        items.Single().Memo.Should().BeEmpty();
    }

    /// <summary>
    /// 読み込む前のグリッドを作る。この後は、テストもグリッドも1つずつ順に動く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>グリッド。</returns>
    private static StashBoardViewModel CreateBoard(StashTestContext context)
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        return new(context.Mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);
    }

    /// <summary>
    /// コマンドを実行する。
    /// </summary>
    /// <param name="command">コマンド。</param>
    /// <param name="parameter">引数。</param>
    private static void Execute(ICommand command, object? parameter) => command.Execute(parameter);

    /// <summary>
    /// 条件が満たされるまで待つ。10秒で打ち切る。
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
