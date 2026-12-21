using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.StashBoard;
using System.Windows.Input;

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

    /// <summary>続けて押した Delete と Ctrl + Z は、押した順に行う。外したものがそのまま戻る。</summary>
    [Fact]
    public async Task Unstash_と_Undo_を続けて押しても押した順に行う()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        Execute(board.MoveSelectionCommand, 1);

        Execute(board.UnstashSelectedCommand, Unit.Default);
        Execute(board.UndoCommand, Unit.Default);
        Execute(board.UnstashCommand, board.Tiles[2]);
        // 途中(b を外した直後)も 2 件なので、最後の操作の結果がそろうまで待つ
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2 && board.UndoText.Value == "「c.txt」を元に戻す");

        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(paths[0], paths[1]);
        board.UndoText.Value.Should().Be("「c.txt」を元に戻す");
    }

    /// <summary>「元に戻す」のボタンは、押したときに示していた項目を戻す。後から終わった解除の項目ではない。</summary>
    [Fact]
    public async Task Undo_ボタンは示していた項目を戻す()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        Execute(board.UnstashCommand, board.Tiles[0]);
        // 読み込み直しが終わるまで待つ。終わる前のマスを選ぶと、別の項目を外してしまう
        await WaitUntilAsync(() => board.UndoText.Value == "「a.txt」を元に戻す" && TargetsOf(board).SequenceEqual([paths[1], paths[2]]));

        // b(a を外したので先頭のマス)の解除が終わる前に、a を示しているボタンを押す
        Execute(board.UnstashCommand, board.Tiles[0]);
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2 && board.UndoText.Value == "「b.txt」を元に戻す");

        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(paths[0], paths[2]);
    }

    /// <summary>後から外した項目より先に、前に外した項目をボタンで戻しても、残りは Ctrl + Z で元の位置に戻る。</summary>
    [Fact]
    public async Task Undo_ボタンで先に戻しても残りは元の位置に戻る()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "x.txt", "b.txt");
        Execute(board.UnstashCommand, board.Tiles[0]);
        await WaitUntilAsync(() => board.UndoText.Value == "「a.txt」を元に戻す" && TargetsOf(board).SequenceEqual([paths[1], paths[2]]));

        // [x, b] から b を外す前に、a を示すボタンを押す。a が戻って [a, x] になる
        Execute(board.UnstashCommand, board.Tiles[1]);
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2 && board.UndoText.Value == "「b.txt」を元に戻す");
        Execute(board.UndoByKeyCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 3);

        board.Tiles.Where(t => !t.IsEmpty).Select(t => t.Item!.Target).Should().Equal(paths);
    }

    /// <summary>末尾にあった項目をボタンで先に戻しても、その前にあった項目は Ctrl + Z で元の位置に戻る。</summary>
    [Fact]
    public async Task Undo_末尾の項目を先に戻しても前の項目は元の位置に戻る()
    {
        using var context = new StashTestContext();
        using var board = CreateBoard(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");
        Execute(board.UnstashCommand, board.Tiles[2]);
        await WaitUntilAsync(() => board.UndoText.Value == "「c.txt」を元に戻す" && TargetsOf(board).SequenceEqual([paths[0], paths[1]]));

        // [a, b] から b を外す前に、c を示すボタンを押す。c は項目の数で丸められて [a, c] になる
        Execute(board.UnstashCommand, board.Tiles[1]);
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => board.UndoText.Value == "「b.txt」を元に戻す" && TargetsOf(board).SequenceEqual([paths[0], paths[2]]));
        Execute(board.UndoByKeyCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 3);

        TargetsOf(board).Should().Equal(paths);
    }

    /// <summary>まだ戻していない項目の戻す位置を、項目を 1 つ戻した後の並びに合わせる。</summary>
    /// <param name="position">まだ戻していない項目の戻す位置。</param>
    /// <param name="restoredAt">戻した項目の戻す位置。</param>
    /// <param name="registeredAt">同じ対象を登録し直していたときの位置。無ければ -1。</param>
    /// <param name="expected">直した位置。</param>
    [Theory]
    [InlineData(1, 0, -1, 2)] // 前に差し込んだら後ろへずれる
    [InlineData(1, 2, -1, 1)] // 後ろに差し込んだらそのまま(丸める前の位置で比べる)
    [InlineData(2, 0, 0, 2)]  // 登録し直していた項目が同じ位置のままなら、そのまま
    [InlineData(1, 0, 2, 2)]  // 後ろにあった項目を前へ動かしたら、間の項目は後ろへずれる
    [InlineData(2, 3, 0, 1)]  // 前にあった項目を後ろへ動かしたら、間の項目は前へずれる
    public void ShiftForRestore_戻した後の並びに合わせる(int position, int restoredAt, int registeredAt, int expected) =>
        StashBoardViewModel.ShiftForRestore(position, restoredAt, registeredAt).Should().Be(expected);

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
    /// キーを使える状態のグリッドを作る。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>グリッド。</returns>
    private static StashBoardViewModel CreateBoard(StashTestContext context) =>
        new(context.Mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);

    /// <summary>
    /// ファイルを作って登録し、読み込みを待つ。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="board">グリッド。</param>
    /// <param name="names">ファイル名。</param>
    /// <returns>登録したファイルのパス(並び順)。</returns>
    private static async Task<List<string>> StashAsync(StashTestContext context, StashBoardViewModel board, params string[] names)
    {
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
        while (!TryCheck(condition))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }

        // 続きの処理(リンク切れの確認など)が終わるのを少し待つ
        await Task.Delay(30);
    }

    /// <summary>
    /// 条件を調べる。マスを作り直している途中で一覧を読んで失敗したら、まだ満たされていないと見なす。
    /// </summary>
    /// <remarks>
    /// テストには UI スレッドが無く、ViewModel の続きの処理がスレッドプールで動くため、読んでいる間に一覧が変わることがある。
    /// </remarks>
    /// <param name="condition">条件。</param>
    /// <returns>満たされていれば <see langword="true"/>。</returns>
    private static bool TryCheck(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
