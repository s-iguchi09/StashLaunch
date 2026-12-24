using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.InstantSearch;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.IO;
using System.Windows.Input;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardViewModel"/> の、メモの保存や読み込みに失敗したときと、終わる前に書き直したときのテスト。
/// </summary>
public class StashBoardMemoTests
{
    /// <summary>保存できなかったら、入力した文のまま編集を続け、もう一度確定すると保存する。</summary>
    [Fact]
    public async Task CommitMemo_保存できなければ入力した文で編集を続ける()
    {
        using var context = new StashTestContext();
        var mediator = new FaultyMediator(context.Mediator) { FailsSave = _ => true };
        using var board = await CreateBoardAsync(context, mediator, "a.txt");

        await CommitAsync(board, 0, " A ");
        var tile = board.Tiles[0];
        var editing = tile.IsEditingMemo.Value;
        var text = tile.EditingMemo.Value;
        var saved = await MemosAsync(context);
        var message = board.Message.Value;
        mediator.FailsSave = _ => false;
        Execute(board.CommitMemoCommand, tile);
        await WaitUntilAsync(() => board.IsIdle);

        editing.Should().BeTrue();
        text.Should().Be(" A ");
        saved.Should().Equal(string.Empty);
        message.Should().NotBeEmpty();
        board.Message.Value.Should().BeEmpty("保存できたら、前の失敗の案内は残さないため");
        (await MemosAsync(context)).Should().Equal("A");
        board.Tiles[0].IsEditingMemo.Value.Should().BeFalse();
    }

    /// <summary>保存と読み込みの両方に失敗しても、どの項目の入力も残し、読み込めるようになったら 1 つずつ編集を続ける。</summary>
    [Fact]
    public async Task CommitMemo_読み込みにも失敗したら項目ごとに入力を残す()
    {
        using var context = new StashTestContext();
        var mediator = new FaultyMediator(context.Mediator);
        using var board = await CreateBoardAsync(context, mediator, "a.txt", "b.txt");
        mediator.FailsSave = _ => true;
        mediator.FailsLoad = true;

        Edit(board, board.Tiles[0], "A");
        Execute(board.CommitMemoCommand, board.Tiles[0]);
        Edit(board, board.Tiles[1], "B");
        Execute(board.CommitMemoCommand, board.Tiles[1]);
        await WaitUntilAsync(() => board.IsIdle);
        var empty = board.Tiles.All(t => t.IsEmpty);

        mediator.FailsSave = _ => false;
        mediator.FailsLoad = false;
        await board.LoadAsync();
        var first = board.Tiles.Single(t => t.IsEditingMemo.Value);
        var firstText = first.EditingMemo.Value;
        Execute(board.CommitMemoCommand, first);
        await WaitUntilAsync(() => board.IsIdle);
        var second = board.Tiles.Single(t => t.IsEditingMemo.Value);

        empty.Should().BeTrue();
        firstText.Should().Be("A");
        second.EditingMemo.Value.Should().Be("B");
        (await MemosAsync(context)).Should().Equal("A", string.Empty);
    }

    /// <summary>先の保存に失敗しても、同じ項目を後から確定していたら、後の値を残し、先の入力は戻さない。</summary>
    [Fact]
    public async Task CommitMemo_後から確定した値を先の失敗で戻さない()
    {
        using var context = new StashTestContext();
        var mediator = new FaultyMediator(context.Mediator) { FailsSave = command => command.Memo == "X" };
        using var board = await CreateBoardAsync(context, mediator, "a.txt");
        var tile = board.Tiles[0];

        Edit(board, tile, "X");
        Execute(board.CommitMemoCommand, tile);
        Edit(board, tile, "Y");
        Execute(board.CommitMemoCommand, tile);
        await WaitUntilAsync(() => board.IsIdle);

        (await MemosAsync(context)).Should().Equal("Y");
        board.Tiles.Should().NotContain(t => t.IsEditingMemo.Value);
    }

    /// <summary>保存できなかった項目を開き直すと入力した文から始まり、元のメモに戻して確定したら、その入力は二度と戻さない。</summary>
    [Fact]
    public async Task BeginMemo_保存できなかった入力から始め確定したら捨てる()
    {
        using var context = new StashTestContext();
        var mediator = new FaultyMediator(context.Mediator);
        using var board = await CreateBoardAsync(context, mediator, "a.txt", "b.txt");
        mediator.FailsSave = _ => true;

        // 失敗する前に別の項目を書き始め、失敗した入力がすぐには戻らないようにする
        Edit(board, board.Tiles[0], "X");
        Execute(board.CommitMemoCommand, board.Tiles[0]);
        Edit(board, board.Tiles[1], "途中");
        await WaitUntilAsync(() => board.IsIdle);
        var other = board.Tiles.Single(t => t.IsEditingMemo.Value).Index;
        Execute(board.CancelMemoCommand, board.Tiles[1]);

        Execute(board.BeginMemoCommand, board.Tiles[0]);
        var text = board.Tiles[0].EditingMemo.Value;
        board.Tiles[0].EditingMemo.Value = string.Empty;
        Execute(board.CommitMemoCommand, board.Tiles[0]);
        await board.LoadAsync();

        other.Should().Be(1);
        text.Should().Be("X");
        board.Tiles.Should().NotContain(t => t.IsEditingMemo.Value);
    }

    /// <summary>保存の後の読み直しが終わる前に書き直しても、保存したメモから始まり、最後に確定した値を保存する。</summary>
    [Fact]
    public async Task CommitMemo_読み直しの間に確定した値を残す()
    {
        using var context = new StashTestContext();
        var mediator = new FaultyMediator(context.Mediator);
        using var board = await CreateBoardAsync(context, mediator, "a.txt");
        var tile = board.Tiles[0];
        var gate = new TaskCompletionSource();
        mediator.LoadGate = gate.Task;

        Edit(board, tile, "A");
        Execute(board.CommitMemoCommand, tile);
        await WaitUntilAsync(() => mediator.WaitingLoads > 0);
        Execute(board.BeginMemoCommand, tile);
        var text = tile.EditingMemo.Value;
        tile.EditingMemo.Value = string.Empty;
        Execute(board.CommitMemoCommand, tile);
        gate.SetResult();
        await WaitUntilAsync(() => board.IsIdle);

        text.Should().Be("A");
        (await MemosAsync(context)).Should().Equal(string.Empty);
        board.Tiles[0].Item!.Memo.Should().BeEmpty();
    }

    /// <summary>書いている途中に読み込みが失敗しても、読み込めるようになったら続きを書ける。</summary>
    [Fact]
    public async Task LoadAsync_失敗しても書いている途中のメモを残す()
    {
        using var context = new StashTestContext();
        var mediator = new FaultyMediator(context.Mediator);
        using var board = await CreateBoardAsync(context, mediator, "a.txt");
        Edit(board, board.Tiles[0], "途中");

        mediator.FailsLoad = true;
        await board.LoadAsync();
        mediator.FailsLoad = false;
        await board.LoadAsync();

        board.Tiles[0].IsEditingMemo.Value.Should().BeTrue();
        board.Tiles[0].EditingMemo.Value.Should().Be("途中");
    }

    /// <summary>確定する前に項目が無くなっていたら、保存できなかったことを知らせる。</summary>
    [Fact]
    public async Task CommitMemo_項目が無くなっていれば知らせる()
    {
        using var context = new StashTestContext();
        using var board = await CreateBoardAsync(context, context.Mediator, "a.txt", "b.txt");
        await context.Mediator.SendAsync(new UnstashItemCommand(board.Tiles[0].Item!.Id));

        await CommitAsync(board, 0, "A");

        board.Message.Value.Should().Contain("a.txt").And.Contain("保存できませんでした");
        (await MemosAsync(context)).Should().Equal(string.Empty);
        board.Tiles.Should().NotContain(t => t.IsEditingMemo.Value);
    }

    /// <summary>検索から外した項目も、メモごと元に戻せる。同じ対象を登録し直していても、メモを戻す。</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_検索から外した項目をメモごと戻す(bool restash)
    {
        using var context = new StashTestContext();
        using var board = await CreateBoardAsync(context, context.Mediator, "a.txt", "b.txt");
        await CommitAsync(board, 0, "A");
        var item = board.Tiles[0].Item!;
        var toggle = new ToggleStashCommand(StashDatabase.DefaultTabId, new IndexEntry(item.Kind, item.Target, item.DisplayName, string.Empty));
        for (var i = 0; i < (restash ? 2 : 1); i++)
            await board.EnqueueExternalChangeAsync(ct => context.Mediator.SendAsync(toggle, ct), _ => true, toggled => toggled.Removed);
        await WaitUntilAsync(() => board.IsIdle);

        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => board.IsIdle);

        (await MemosAsync(context)).Should().Equal("A", string.Empty);
    }

    /// <summary>
    /// ファイルを登録したグリッドを作る。この後は、テストもグリッドも 1 つずつ順に動く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="mediator">グリッドが使う送り先。</param>
    /// <param name="names">登録するファイルの名前。</param>
    /// <returns>グリッド。</returns>
    private static async Task<StashBoardViewModel> CreateBoardAsync(StashTestContext context, IMediator mediator, params string[] names)
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, names.Select(context.CreateFile).ToList(), 0));
        var board = new StashBoardViewModel(mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);
        await Task.Yield();
        await board.LoadAsync();
        return board;
    }

    /// <summary>
    /// メモを書き始め、文を入れる。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <param name="tile">項目のマス。</param>
    /// <param name="text">入れる文。</param>
    private static void Edit(StashBoardViewModel board, StashTileViewModel tile, string text)
    {
        Execute(board.BeginMemoCommand, tile);
        tile.EditingMemo.Value = text;
    }

    /// <summary>
    /// メモを書いて確定し、待ち行列が空くまで待つ。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <param name="index">項目の位置。</param>
    /// <param name="text">入れる文。</param>
    /// <returns>処理の完了。</returns>
    private static async Task CommitAsync(StashBoardViewModel board, int index, string text)
    {
        var tile = board.Tiles[index];
        Edit(board, tile, text);
        Execute(board.CommitMemoCommand, tile);
        await WaitUntilAsync(() => board.IsIdle);
    }

    /// <summary>
    /// データベースのメモを、並び順に読む。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>メモの一覧。</returns>
    private static async Task<List<string>> MemosAsync(StashTestContext context) =>
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Select(item => item.Memo).ToList();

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
    }

    /// <summary>
    /// メモの保存と項目の読み込みを、失敗させたり待たせたりできる送り先。ほかの要求はそのまま渡す。
    /// </summary>
    /// <param name="inner">本物の送り先。</param>
    private sealed class FaultyMediator(IMediator inner) : IMediator
    {
        /// <summary>メモの保存を失敗させるかどうか。</summary>
        public Func<SetItemMemoCommand, bool> FailsSave { get; set; } = _ => false;

        /// <summary>項目の読み込みを失敗させるかどうか。</summary>
        public bool FailsLoad { get; set; }

        /// <summary>項目の読み込みを待たせる処理。</summary>
        public Task LoadGate { get; set; } = Task.CompletedTask;

        /// <summary>待たせている読み込みの数。</summary>
        public int WaitingLoads { get; private set; }

        /// <summary>
        /// 要求を渡す。メモの保存は、決めたとおりに失敗させる。
        /// </summary>
        public ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default) =>
            command is SetItemMemoCommand memo && FailsSave(memo)
                ? ValueTask.FromException<TResult>(new IOException("保存の失敗"))
                : inner.SendAsync(command, cancellationToken);

        /// <summary>
        /// 要求を渡す。項目の読み込みは、決めたとおりに待たせるか失敗させる。
        /// </summary>
        public async ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
        {
            if (query is GetTabItemsQuery)
            {
                if (FailsLoad)
                    throw new IOException("読み込みの失敗");
                if (!LoadGate.IsCompleted)
                {
                    WaitingLoads++;
                    await LoadGate;
                    WaitingLoads--;
                }
            }

            return await inner.QueryAsync(query, cancellationToken);
        }
    }
}
