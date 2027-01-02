using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.IO;
using System.Windows.Input;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardViewModel"/> の、入力や起動の途中でウィンドウを隠したりタブを切り替えたりしたときのテスト。
/// </summary>
public class StashBoardInterruptionTests
{
    /// <summary>タブの名前を打っている途中でウィンドウを隠しても、打った名前を保存する。空白だけなら元の名前のままにする。</summary>
    /// <param name="typed">打った名前。</param>
    /// <param name="expected">隠した後の名前。</param>
    [Theory]
    [InlineData(" 案件 ", "案件")]
    [InlineData("  ", "タブ 2")]
    public async Task Reset_打っている途中のタブの名前を保存する(string typed, string expected)
    {
        using var context = new StashTestContext();
        using var board = await CreateBoardAsync(context.Mediator);
        var tab = await AddTabAsync(board);
        tab.EditingName.Value = typed;

        board.Reset();
        await WaitUntilAsync(() => board.IsIdle);

        tab.IsEditing.Value.Should().BeFalse();
        tab.Name.Value.Should().Be(expected);
        (await context.Mediator.QueryAsync(new GetTabsQuery())).Select(t => t.Name).Should().Equal("Stash", expected);
    }

    /// <summary>別のタブの名前を変え始めたら、打っている途中だった名前を保存する。</summary>
    [Fact]
    public async Task BeginRename_ほかのタブで打っている途中の名前を保存する()
    {
        using var context = new StashTestContext();
        using var board = await CreateBoardAsync(context.Mediator);
        var tab = await AddTabAsync(board);
        tab.EditingName.Value = "案件";

        Execute(board.BeginRenameCommand, board.Tabs[0]);
        await WaitUntilAsync(() => board.IsIdle);

        board.Tabs[0].IsEditing.Value.Should().BeTrue();
        tab.IsEditing.Value.Should().BeFalse();
        (await context.Mediator.QueryAsync(new GetTabsQuery())).Select(t => t.Name).Should().Equal("Stash", "案件");
    }

    /// <summary>メモを書いている途中でウィンドウを隠すかタブを切り替えると、そこまでの文を保存する。</summary>
    /// <param name="hides">ウィンドウを隠すなら true、タブを切り替えるなら false。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 書いている途中のメモを保存する(bool hides)
    {
        using var context = new StashTestContext();
        using var board = await CreateBoardAsync(context.Mediator);
        var tab = await AddTabAsync(board);
        Execute(board.CancelRenameCommand, tab);
        await DropAsync(board, context.CreateFile("a.txt"));
        Execute(board.BeginMemoCommand, board.Tiles[0]);
        board.Tiles[0].EditingMemo.Value = "下書き";

        if (hides)
            board.Reset();
        else
            Execute(board.SelectTabCommand, board.Tabs[0]);
        await WaitUntilAsync(() => board.IsIdle);

        (await context.Mediator.QueryAsync(new GetTabItemsQuery(tab.Id))).Select(item => item.Memo).Should().Equal("下書き");
    }

    /// <summary>起動の結果を待つ間にタブを切り替えても、開けなかったことを知らせる。</summary>
    [Fact]
    public async Task Launch_待つ間にタブを切り替えても失敗を知らせる()
    {
        using var context = new StashTestContext();
        var mediator = new PendingLaunchMediator(context.Mediator);
        using var board = await CreateBoardAsync(mediator);
        var tab = await AddTabAsync(board);
        Execute(board.CancelRenameCommand, tab);
        await DropAsync(board, context.CreateFile("a.txt"));

        Execute(board.LaunchCommand, board.Tiles[0]);
        await WaitUntilAsync(() => mediator.Requested);
        Execute(board.SelectTabCommand, board.Tabs[0]);
        mediator.Result.SetResult(new LaunchResult(false, true, "見つかりません。"));
        await WaitUntilAsync(() => board.IsIdle);

        board.Message.Value.Should().StartWith("「a.txt」を開けません。");
    }

    /// <summary>
    /// グリッドを作り、読み込む。この後は、テストもグリッドも1つずつ順に動く。
    /// </summary>
    /// <param name="mediator">グリッドが使う送り先。</param>
    /// <returns>グリッド。</returns>
    private static Task<StashBoardViewModel> CreateBoardAsync(IMediator mediator)
    {
        // async メソッドの中で設定すると、戻るときに元へ戻り、呼び出し元のテストが別のスレッドで動くので、ここで設定する
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        return LoadBoardAsync(mediator);
    }

    /// <summary>
    /// グリッドを作り、読み込む。
    /// </summary>
    /// <param name="mediator">グリッドが使う送り先。</param>
    /// <returns>グリッド。</returns>
    private static async Task<StashBoardViewModel> LoadBoardAsync(IMediator mediator)
    {
        var board = new StashBoardViewModel(mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);
        await Task.Yield();
        await board.LoadAsync();
        return board;
    }

    /// <summary>
    /// タブを追加し、名前を打てるようになるまで待つ。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <returns>追加したタブ。</returns>
    private static async Task<TabViewModel> AddTabAsync(StashBoardViewModel board)
    {
        Execute(board.AddTabCommand, Unit.Default);
        await WaitUntilAsync(() => board.IsIdle && board.CurrentTab.Value.IsEditing.Value);
        return board.CurrentTab.Value;
    }

    /// <summary>
    /// 今のタブにファイルを登録し、並ぶまで待つ。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <param name="path">ファイル。</param>
    /// <returns>登録の完了。</returns>
    private static async Task DropAsync(StashBoardViewModel board, string path)
    {
        Execute(board.DropCommand, new StashDrop(0, [path], null));
        await WaitUntilAsync(() => board.IsIdle && board.Tiles.Any(t => !t.IsEmpty));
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
    }

    /// <summary>
    /// 起動の結果を、テストが決めるまで待たせる送り先。ほかの要求はそのまま渡す。
    /// </summary>
    /// <param name="inner">本物の送り先。</param>
    private sealed class PendingLaunchMediator(IMediator inner) : IMediator
    {
        /// <summary>起動の結果。</summary>
        public TaskCompletionSource<LaunchResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>起動の要求が届いたかどうか。</summary>
        public bool Requested { get; private set; }

        /// <summary>
        /// 要求を渡す。起動は、決めた結果を返す。
        /// </summary>
        public async ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            if (command is not LaunchItemCommand)
                return await inner.SendAsync(command, cancellationToken);
            Requested = true;
            return (TResult)(object)await Result.Task;
        }

        /// <summary>
        /// 要求をそのまま渡す。
        /// </summary>
        public ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default) =>
            inner.QueryAsync(query, cancellationToken);
    }
}
