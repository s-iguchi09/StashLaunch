using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Persistence;
using System.Windows.Input;
using System.Windows.Media;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardViewModel"/> のテスト。本物のハンドラーと一時フォルダのデータベースを使う。
/// </summary>
public class StashBoardViewModelTests
{
    /// <summary>落とした位置に登録し、空きのマスで行の終わりまで埋める。</summary>
    [Fact]
    public async Task Drop_落とした位置に登録する()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");

        Execute(board.DropCommand, new StashDrop(0, [a], null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 1);
        Execute(board.DropCommand, new StashDrop(0, [b], null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2);

        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(b, a);
        board.Tiles.Should().HaveCount(StashBoardViewModel.Columns * StashBoardViewModel.VisibleRows);
    }

    /// <summary>選ぶマスは、項目のある範囲から出ない。最初の操作で先頭を選ぶ。</summary>
    [Fact]
    public async Task MoveSelection_項目の範囲から出ない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await StashAsync(context, board, "a.txt", "b.txt", "c.txt");

        Execute(board.MoveSelectionCommand, StashBoardViewModel.Columns);
        var first = board.SelectedIndex.Value;
        Execute(board.MoveSelectionCommand, StashBoardViewModel.Columns);
        var clamped = board.SelectedIndex.Value;
        Execute(board.MoveSelectionCommand, -1);

        first.Should().Be(0);
        clamped.Should().Be(2);
        board.SelectedIndex.Value.Should().Be(1);
        board.Tiles[1].IsSelected.Value.Should().BeTrue();
    }

    /// <summary>Delete で外し、Ctrl + Z で元の位置に戻して選ぶ。</summary>
    [Fact]
    public async Task Unstash_と_Undo_で元に戻る()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        Execute(board.MoveSelectionCommand, 1);
        Execute(board.MoveSelectionCommand, 1);

        Execute(board.UnstashSelectedCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2);
        var undoText = board.UndoText.Value;
        Execute(board.UndoByKeyCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 3);

        undoText.Should().Be("「b.txt」を元に戻す");
        board.UndoText.Value.Should().BeEmpty();
        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(paths);
        board.SelectedIndex.Value.Should().Be(1);
    }

    /// <summary>登録できるものが無いドロップは、一覧を読み込み直さずに案内だけを出す。</summary>
    /// <param name="targets">落とした対象。</param>
    [Theory]
    [InlineData]
    [InlineData("hello")]
    public async Task Drop_登録できるものが無ければ案内する(params string[] targets)
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await StashAsync(context, board, "a.txt");
        var messages = new List<string>();
        using var subscription = board.Message.Subscribe(messages.Add);
        var loads = context.LoadCount;

        Execute(board.DropCommand, new StashDrop(0, targets, null));
        // 後ろに登録を 1 つ入れ、それが終われば、登録できないドロップの処理も済んでいる
        Execute(board.DropCommand, new StashDrop(1, [context.CreateFile("b.txt")], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);

        messages.Should().Contain("登録できるファイル、フォルダ、URL がありませんでした。");
        context.LoadCount.Should().Be(loads + 1, "読み込み直すのは、後ろに入れた登録の分だけ");
    }

    /// <summary>ネットワークの場所のアイコンが返ってこなくても、この PC の中の項目のアイコンは出る。</summary>
    [Fact]
    public async Task Load_ネットワークの項目が遅くてもほかのアイコンは出る()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await Task.Yield();
        var pending = new TaskCompletionSource<ImageSource?>();
        ImageSource icon = new DrawingImage();
        icon.Freeze();
        context.LoadIcon = item => item.IsRemote ? pending.Task : Task.FromResult<ImageSource?>(icon);

        // \\?\ で始まるパスはネットワークの場所として扱うので、本物のネットワークを使わずに試せる
        Execute(board.DropCommand, new StashDrop(0, [@"\\?\" + context.CreateFile("remote.txt"), context.CreateFile("local.txt")], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 2 && board.Tiles[1].Icon.Value is not null);

        board.Tiles[0].Item!.IsRemote.Should().BeTrue();
        board.Tiles[0].Icon.Value.Should().BeNull();
        pending.SetResult(icon);
        await WaitUntilAsync(() => board.Tiles[0].Icon.Value is not null);
    }

    /// <summary>Ctrl + Z は、先に受け付けた操作が終わるまで受け付けない。終わってから押すと、外したものがそのまま戻る。</summary>
    [Fact]
    public async Task Undo_キーは操作が終わってから受け付ける()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        ICommand undo = board.UndoByKeyCommand;
        Execute(board.UnstashCommand, board.Tiles[2]);
        await WaitUntilAsync(() => undo.CanExecute(null));

        // 戻せる項目(c)がある状態で b を外し始めたら、終わるまで受け付けない
        Execute(board.UnstashCommand, board.Tiles[1]);
        undo.CanExecute(null).Should().BeFalse();
        await WaitUntilAsync(() => undo.CanExecute(null) && board.UndoText.Value == "「b.txt」を元に戻す");
        Execute(undo, Unit.Default);
        await WaitUntilAsync(() => TargetsOf(board).Count == 2 && board.UndoText.Value == "「c.txt」を元に戻す");
        Execute(undo, Unit.Default);
        await WaitUntilAsync(() => TargetsOf(board).Count == 3);
        Execute(board.UnstashCommand, board.Tiles[2]);
        // 途中(b を外した直後)も 2 件なので、最後の操作の結果がそろうまで待つ
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2 && board.UndoText.Value == "「c.txt」を元に戻す");

        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(paths[0], paths[1]);
        board.UndoText.Value.Should().Be("「c.txt」を元に戻す");
    }

    /// <summary>「元に戻す」のボタンは、操作が終わるまで押せない。終わると、示している項目(最後に外したもの)を戻す。</summary>
    [Fact]
    public async Task Undo_ボタンは操作が終わるまで押せない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        var a = board.Tiles[0];
        var b = board.Tiles[1];
        ICommand undo = board.UndoCommand;
        Execute(board.UnstashCommand, a);
        await WaitUntilAsync(() => undo.CanExecute(null) && board.UndoText.Value == "「a.txt」を元に戻す");

        // a を示している間に b を外し始めたら、b の解除が終わるまで押せない
        Execute(board.UnstashCommand, b);
        undo.CanExecute(null).Should().BeFalse();
        await WaitUntilAsync(() => undo.CanExecute(null) && board.UndoText.Value == "「b.txt」を元に戻す");
        Execute(undo, Unit.Default);
        await WaitUntilAsync(() => undo.CanExecute(null) && board.UndoText.Value == "「a.txt」を元に戻す");
        Execute(undo, Unit.Default);
        await WaitUntilAsync(() => TargetsOf(board).Count == 3);

        TargetsOf(board).Should().Equal(paths);
        undo.CanExecute(null).Should().BeFalse();
    }

    /// <summary>外す前のマスで受け付けた操作は、元に戻した後の項目には効かない。</summary>
    [Fact]
    public async Task Undo_外す前のマスで受け付けた操作は戻した項目に効かない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        var a = board.Tiles[0];
        var c = board.Tiles[2];
        Execute(board.MoveSelectionCommand, 1);

        Execute(board.UnstashSelectedCommand, Unit.Default);
        Execute(board.UndoByKeyCommand, Unit.Default);
        Execute(board.MoveSelectedItemCommand, 1);
        Execute(board.LaunchCommand, a);
        Execute(board.UnstashCommand, a);
        // 後ろにもう 1 つ解除を入れ、それが終われば、ここまでの操作も済んでいる
        Execute(board.UnstashCommand, c);
        await WaitUntilAsync(() => board.UndoText.Value == "「c.txt」を元に戻す" && TargetsOf(board).Count == 2);

        TargetsOf(board).Should().Equal(paths[0], paths[1]);
        context.Launcher.Launched.Should().BeEmpty();
    }

    /// <summary>解除を受け付けた後に押した起動は、解除が終わってから行い、外れた項目は起動しない。</summary>
    [Fact]
    public async Task Launch_先に受け付けた解除で外れた項目は起動しない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await StashAsync(context, board, "a.txt", "b.txt");
        var a = board.Tiles[0];
        var b = board.Tiles[1];

        Execute(board.UnstashCommand, a);
        Execute(board.LaunchCommand, a);
        // 起動の後ろにもう 1 つ解除を入れ、それが終われば起動も済んでいる
        Execute(board.UnstashCommand, b);
        await WaitUntilAsync(() => board.Tiles.All(t => t.IsEmpty));

        context.Launcher.Launched.Should().BeEmpty();
    }

    /// <summary>Ctrl + 矢印で、選んでいる項目を動かし、選択もついていく。</summary>
    [Fact]
    public async Task MoveSelectedItem_項目を動かす()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        Execute(board.MoveSelectionCommand, 1);

        Execute(board.MoveSelectedItemCommand, 1);
        await WaitUntilAsync(() => board.Tiles[1].Item?.Target == paths[0]);

        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(paths[1], paths[0], paths[2]);
        board.SelectedIndex.Value.Should().Be(1);
    }

    /// <summary>起動できたら通知する。</summary>
    [Fact]
    public async Task Launch_起動できたら通知する()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt");
        var launched = 0;
        using var subscription = board.Launched.Subscribe(_ => launched++);

        Execute(board.LaunchCommand, board.Tiles[0]);
        await WaitUntilAsync(() => launched == 1);

        context.Launcher.Launched.Should().Equal(paths[0]);
        board.Message.Value.Should().BeEmpty();
    }

    /// <summary>起動を待つ間に窓を隠したら、起動はするが、出し直した窓には結果を反映しない。</summary>
    [Fact]
    public async Task Launch_待つ間に窓を隠したら結果を反映しない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt");
        using var gate = new ManualResetEventSlim();
        context.Launcher.BeforeLaunch = () => gate.Wait(TimeSpan.FromSeconds(10));
        var launched = 0;
        using var subscription = board.Launched.Subscribe(_ => launched++);

        Execute(board.LaunchCommand, board.Tiles[0]);
        await Task.Delay(50);
        board.Reset();
        gate.Set();
        // 後ろに解除を 1 つ入れ、それが終われば、起動の結果の処理も済んでいる
        Execute(board.UnstashCommand, board.Tiles[1]);
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);

        context.Launcher.Launched.Should().Equal(paths[0]);
        launched.Should().Be(0);
    }

    /// <summary>順番を待つ起動は、その間に窓を隠したら、出し直した窓の選択を変えない。</summary>
    [Fact]
    public async Task Launch_順番を待つ間に窓を隠したら選択を変えない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        var launched = 0;
        using var subscription = board.Launched.Subscribe(_ => launched++);

        // データベースを握って、先に入れた解除を待たせる
        using (var connection = context.Database.Open())
        using (var transaction = connection.BeginTransaction())
        {
            Execute(board.UnstashCommand, board.Tiles[2]);
            Execute(board.LaunchCommand, board.Tiles[0]);
            await Task.Delay(100);
            board.Reset();
        }

        Execute(board.UnstashCommand, board.Tiles[1]);
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);

        context.Launcher.Launched.Should().Equal(paths[0]);
        launched.Should().Be(0);
        board.SelectedIndex.Value.Should().Be(-1);
    }

    /// <summary>窓の外からの変更は、先に受け付けた操作の後に行い、変わったら読み込み直してから結果を返す。</summary>
    [Fact]
    public async Task EnqueueExternalChange_先の操作の後に行い読み込み直す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt");
        var c = context.CreateFile("c.txt");

        Execute(board.UnstashCommand, board.Tiles[0]);
        var result = await board.EnqueueExternalChangeAsync(
            ct => context.Mediator.SendAsync(new StashLaunch.Features.ContextMenu.StashFromContextMenuCommand(StashDatabase.DefaultTabId, [c, paths[1]]), ct),
            result => result.Added.Count > 0);

        result.Added.Should().Equal("c.txt");
        result.Existing.Should().Equal("b.txt");
        TargetsOf(board).Should().Equal(paths[1], c);
    }

    /// <summary>窓の外からの変更が失敗したら、その例外を返し、待ち行列は止めない。</summary>
    [Fact]
    public async Task EnqueueExternalChange_失敗は呼び出し元に返す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt");

        var failed = board.EnqueueExternalChangeAsync<int>(_ => throw new InvalidOperationException("失敗"), _ => true);
        Execute(board.UnstashCommand, board.Tiles[0]);

        await failed.Invoking(task => task).Should().ThrowAsync<InvalidOperationException>();
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        TargetsOf(board).Should().Equal(paths[1]);
    }

    /// <summary>見つからない項目は、淡色にして外し方を案内する。</summary>
    [Fact]
    public async Task Launch_見つからない項目は案内する()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt");
        System.IO.File.Delete(paths[0]);

        Execute(board.LaunchSelectedCommand, Unit.Default);
        Execute(board.MoveSelectionCommand, 1);
        Execute(board.LaunchSelectedCommand, Unit.Default);
        await WaitUntilAsync(() => board.Message.Value.Length > 0);

        board.Tiles[0].IsMissing.Value.Should().BeTrue();
        board.Message.Value.Should().Contain("「a.txt」を開けません").And.Contain("Delete キー");
    }

    /// <summary>隠すときは、マスを作り直さずに、選択と案内を消してリンク切れを調べ直す。</summary>
    [Fact]
    public async Task Reset_マスを作り直さずにリンク切れを調べ直す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt");
        Execute(board.MoveSelectionCommand, 1);
        var tile = board.Tiles[1];
        System.IO.File.Delete(paths[1]);

        board.Reset();
        await WaitUntilAsync(() => tile.IsMissing.Value);

        board.Tiles[1].Should().BeSameAs(tile);
        board.Tiles[0].IsMissing.Value.Should().BeFalse();
        board.SelectedIndex.Value.Should().Be(-1);
    }

    /// <summary>読み込みに失敗したら、古いマスを残さず空にして案内する。</summary>
    [Fact]
    public async Task Load_失敗したら古いマスを残さない()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        await StashAsync(context, board, "a.txt");
        using (var connection = context.Database.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "ALTER TABLE items RENAME TO items_broken;";
            command.ExecuteNonQuery();
        }

        await board.LoadAsync();

        board.Tiles.Should().OnlyContain(tile => tile.IsEmpty);
        board.Message.Value.Should().Be("Stash の内容を読み込めませんでした。ログを確かめてください。");
    }

    /// <summary>起動したときにデータベースを開けなくても、原因が無くなれば、窓を隠したときに読み直す。</summary>
    [Fact]
    public async Task Load_開けなかったデータベースは窓を隠したときに開き直す()
    {
        using var context = new StashTestContext();
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [context.CreateFile("a.txt")], 0));
        SetVersion(context, 999);
        using var broken = new StashTestContext(context.Database.File);
        using var board = CreateBoard(broken);
        await Task.Yield();
        await board.LoadAsync();
        board.Message.Value.Should().NotBeEmpty();

        SetVersion(context, StashDatabase.SchemaVersion);
        board.Reset();
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);

        board.Message.Value.Should().BeEmpty();
    }

    /// <summary>読み直せたら、前の読み込みの失敗の案内を消す。</summary>
    [Fact]
    public async Task Load_読み直せたら失敗の案内を消す()
    {
        using var context = new StashTestContext();
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [context.CreateFile("a.txt")], 0));
        SetVersion(context, 999);
        using var broken = new StashTestContext(context.Database.File);
        using var board = CreateBoard(broken);
        await Task.Yield();
        await board.LoadAsync();
        board.Message.Value.Should().NotBeEmpty();

        SetVersion(context, StashDatabase.SchemaVersion);
        await board.LoadAsync();

        TargetsOf(board).Should().HaveCount(1);
        board.Message.Value.Should().BeEmpty();
    }

    /// <summary>検索欄に文字があるときは、キーの操作を受け付けない。</summary>
    [Fact]
    public void キーを使えないときはコマンドを実行できない()
    {
        using var context = new StashTestContext();
        using var canUseKeys = new ReactiveProperty<bool>(false);
        using var board = new StashBoardViewModel(context.Mediator, canUseKeys, NullLogger<StashBoardViewModel>.Instance);

        ((ICommand)board.MoveSelectionCommand).CanExecute(1).Should().BeFalse();
        ((ICommand)board.UnstashSelectedCommand).CanExecute(null).Should().BeFalse();
        canUseKeys.Value = true;
        ((ICommand)board.MoveSelectionCommand).CanExecute(1).Should().BeTrue();
    }

    /// <summary>
    /// キーを使える状態のグリッドを作る。この後の最初の <c>await</c> から、テストもグリッドも 1 つずつ順に動く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>グリッド。</returns>
    private static StashBoardViewModel CreateBoard(StashTestContext context)
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        return new(context.Mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);
    }

    /// <summary>
    /// ファイルを作って登録し、読み込みを待つ。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="board">グリッド。</param>
    /// <param name="names">ファイル名。</param>
    /// <returns>登録したファイルのパス(並び順)。</returns>
    private static async Task<List<string>> StashAsync(StashTestContext context, StashBoardViewModel board, params string[] names)
    {
        // UI スレッドの代わりのコンテキストへ移ってから操作する
        await Task.Yield();
        var paths = names.Select(context.CreateFile).ToList();
        Execute(board.DropCommand, new StashDrop(0, paths, null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == names.Length);
        return paths;
    }

    /// <summary>
    /// コマンドを実行する。
    /// </summary>
    /// <param name="command">コマンド。</param>
    /// <param name="parameter">引数。</param>
    private static void Execute(ICommand command, object? parameter) => command.Execute(parameter);

    /// <summary>
    /// データベースのファイルに記録された、スキーマの版を書き換える。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="version">版。</param>
    private static void SetVersion(StashTestContext context, int version)
    {
        using var connection = context.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA user_version = {version};";
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// 項目のあるマスの対象を、並び順に取り出す。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <returns>対象の一覧。</returns>
    private static List<string> TargetsOf(StashBoardViewModel board) =>
        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).ToList();

    /// <summary>
    /// 条件が満たされるまで待つ。10 秒で打ち切る(並行して動くほかのテストや、初回の JIT で遅れることがあるため)。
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

        // 続きの処理(リンク切れの確認など)が終わるのを少し待つ
        await Task.Delay(30);
    }
}
