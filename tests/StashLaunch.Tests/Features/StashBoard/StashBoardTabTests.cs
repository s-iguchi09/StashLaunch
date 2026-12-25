using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;
using System.IO;
using System.Windows.Input;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardViewModel"/> のタブ、自動のタブ、フォルダの展開のテスト。本物のハンドラーと一時フォルダのデータベースを使う。
/// </summary>
public class StashBoardTabTests
{
    /// <summary>タブを足すと開いて名前を変え始め、確定した名前を保存する。</summary>
    [Fact]
    public async Task AddTab_足したタブを開いて名前を変え始める()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);

        Execute(board.AddTabByKeyCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tabs.Count == 5 && board.CurrentTab.Value.Id != StashDatabase.DefaultTabId);
        var tab = board.CurrentTab.Value;
        var editing = tab.IsEditing.Value;
        tab.EditingName.Value = " 仕事 ";
        Execute(board.CommitRenameCommand, tab);
        await WaitUntilAsync(() => board.IsManualTab.Value);
        var tabs = await WaitForTabsAsync(context, tabs => tabs.Any(t => t.Name == "仕事"));

        editing.Should().BeTrue();
        tab.IsEditing.Value.Should().BeFalse();
        tab.Name.Value.Should().Be("仕事");
        tabs.Select(t => t.Name).Should().Equal("Stash", "仕事");
        board.Tabs.Select(t => t.Kind).Should().Equal(TabKind.Manual, TabKind.Manual, TabKind.Frequent, TabKind.Recent, TabKind.Category);
    }

    /// <summary>タブを足したときも、名前を変えたときも、保存した後に知らせる。</summary>
    [Fact]
    public async Task TabsChanged_足したときと名前を変えたときに知らせる()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        IReadOnlyList<StashTab> latest = [];
        using var subscription = board.TabsChanged.SubscribeAwait(
            async (_, ct) => latest = await context.Mediator.QueryAsync(new GetTabsQuery(), ct),
            AwaitOperation.Sequential);

        var tab = await AddTabAsync(board);
        await WaitUntilAsync(() => latest.Count == 2);
        Execute(board.BeginRenameCommand, tab);
        tab.EditingName.Value = "仕事";
        Execute(board.CommitRenameCommand, tab);
        await WaitUntilAsync(() => latest.Any(t => t.Name == "仕事"));

        latest.Select(t => t.Name).Should().Equal("Stash", "仕事");
    }

    /// <summary>終了の前に待つと、受け付けた変更の保存がすべて終わってから完了する。</summary>
    [Fact]
    public async Task WaitUntilSettled_受け付けた変更が終わるまで待つ()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var gate = new TaskCompletionSource();
        var file = context.CreateFile("a.txt");
        _ = board.EnqueueExternalChangeAsync(async _ => { await gate.Task; return false; }, changed => changed);
        Execute(board.DropCommand, new StashDrop(0, [file], null));

        var waiting = board.WaitUntilSettledAsync(TimeSpan.FromSeconds(30));
        var wasWaiting = !waiting.IsCompleted;
        gate.SetResult();
        var settled = await waiting;

        wasWaiting.Should().BeTrue();
        settled.Should().BeTrue();
        (await context.TargetsAsync()).Should().Equal(file);
    }

    /// <summary>終わらない操作があっても、上限まで待ったらあきらめる。操作が無ければすぐ完了する。</summary>
    [Fact]
    public async Task WaitUntilSettled_終わらなければあきらめる()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var idle = await board.WaitUntilSettledAsync(TimeSpan.FromSeconds(30));
        var gate = new TaskCompletionSource();
        _ = board.EnqueueExternalChangeAsync(async _ => { await gate.Task; return false; }, changed => changed);

        var settled = await board.WaitUntilSettledAsync(TimeSpan.FromMilliseconds(50));
        gate.SetResult();

        idle.Should().BeTrue();
        settled.Should().BeFalse();
    }

    /// <summary>開いているタブに登録し、ほかのタブには登録しない。</summary>
    [Fact]
    public async Task Drop_開いているタブに登録する()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var tab = await AddTabAsync(board);

        Execute(board.DropCommand, new StashDrop(0, [context.CreateFile("a.txt")], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);

        (await context.TargetsAsync()).Should().BeEmpty();
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(tab.Id))).Should().ContainSingle();
    }

    /// <summary>右クリックのメニューで、マスの項目を別のタブへ動かす。</summary>
    [Fact]
    public async Task SendHere_項目を別のタブへ動かす()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var tab = await AddTabAsync(board);
        Execute(board.SelectTabCommand, board.Tabs[0]);
        await WaitUntilAsync(() => board.CurrentTab.Value.Id == StashDatabase.DefaultTabId);
        var paths = await StashAsync(context, board, "a.txt", "b.txt");

        board.DestinationTabs.Should().Equal(tab);
        Execute(tab.SendHereCommand, board.Tiles[0]);
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);

        TargetsOf(board).Should().Equal(paths[1]);
        board.Message.Value.Should().Be($"「a.txt」を「{tab.Name.Value}」へ移しました。");
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(tab.Id))).Select(i => i.Target).Should().Equal(paths[0]);
    }

    /// <summary>
    /// タブを切り替えたら、読み込みを待たずに前のタブのマスを消す。前のタブのマスから送っても、切り替え先の同じ対象は動かさない。
    /// </summary>
    [Fact]
    public async Task SelectTab_前のタブのマスを消し_別のタブの同じ対象を取り違えない()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var file = context.CreateFile("a.txt");
        var second = await AddTabAsync(board);
        Execute(board.DropCommand, new StashDrop(0, [file], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        var third = await AddTabAsync(board);
        Execute(board.SelectTabCommand, board.Tabs[0]);
        await WaitUntilAsync(() => board.CurrentTab.Value.Id == StashDatabase.DefaultTabId);
        Execute(board.DropCommand, new StashDrop(0, [file], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        var oldTile = board.Tiles[0];

        Execute(board.SelectTabCommand, second);
        TargetsOf(board).Should().BeEmpty();
        Execute(third.SendHereCommand, oldTile);
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        // 操作は 1 つずつ順に行うので、後ろに入れた登録が見えれば、送る操作も終わっている
        Execute(board.DropCommand, new StashDrop(1, [context.CreateFile("b.txt")], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);

        (await context.Mediator.QueryAsync(new GetTabItemsQuery(second.Id))).Select(i => i.Target).Should().Contain(file);
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(third.Id))).Should().BeEmpty();
    }

    /// <summary>タブの見出しへ外のファイルを落とすと、そのタブの末尾に登録する。</summary>
    [Fact]
    public async Task TabDrop_見出しへ落としたファイルをそのタブに登録する()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var tab = await AddTabAsync(board);
        var file = context.CreateFile("a.txt");

        Execute(board.TabDropCommand, new TabDrop(board.Tabs[0], [file], null, null));
        await WaitUntilAsync(() => board.Message.Value.Length > 0);

        board.CurrentTab.Value.Should().BeSameAs(tab);
        (await context.TargetsAsync()).Should().Equal(file);
        board.Message.Value.Should().Be("「Stash」に 1 件を登録しました。");
    }

    /// <summary>すべて外した項目は、元に戻すと元の並びで戻る。</summary>
    [Fact]
    public async Task ClearTab_と_Undo_で元に戻る()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var paths = await StashAsync(context, board, "a.txt", "b.txt", "c.txt");

        Execute(board.ClearTabCommand, board.CurrentTab.Value);
        await WaitUntilAsync(() => TargetsOf(board).Count == 0 && board.UndoText.Value.Length > 0);
        var undoText = board.UndoText.Value;
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => TargetsOf(board).Count == 3);

        undoText.Should().Be("「Stash」の 3 件を元に戻す");
        TargetsOf(board).Should().Equal(paths);
    }

    /// <summary>タブを消すと最初のタブに戻り、元に戻すとタブと項目が戻って開く。</summary>
    [Fact]
    public async Task DeleteTab_と_Undo_でタブが戻る()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var tab = await AddTabAsync(board);
        var paths = await StashAsync(context, board, "a.txt");

        Execute(board.DeleteTabCommand, tab);
        await WaitUntilAsync(() => board.Tabs.Count == 4);
        var afterDelete = board.CurrentTab.Value.Id;
        var undoText = board.UndoText.Value;
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tabs.Count == 5 && TargetsOf(board).Count == 1);

        afterDelete.Should().Be(StashDatabase.DefaultTabId);
        undoText.Should().Be($"タブ「{tab.Name.Value}」を元に戻す");
        board.CurrentTab.Value.Name.Value.Should().Be(tab.Name.Value);
        TargetsOf(board).Should().Equal(paths);
    }

    /// <summary>すべて外してからタブを消し、続けて 2 回元に戻すと、戻したタブに項目も戻る。</summary>
    [Fact]
    public async Task ClearTab_と_DeleteTab_を続けて元に戻す()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var tab = await AddTabAsync(board);
        var paths = await StashAsync(context, board, "a.txt", "b.txt");

        Execute(board.ClearTabCommand, tab);
        await WaitUntilAsync(() => TargetsOf(board).Count == 0 && board.UndoText.Value.Length > 0);
        Execute(board.DeleteTabCommand, tab);
        await WaitUntilAsync(() => board.Tabs.Count == 4 && board.UndoCommand.CanExecute());
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tabs.Count == 5 && board.UndoCommand.CanExecute());
        Execute(board.UndoCommand, Unit.Default);
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);

        board.CurrentTab.Value.Name.Value.Should().Be(tab.Name.Value);
        TargetsOf(board).Should().Equal(paths);
        board.UndoText.Value.Should().BeEmpty();
    }

    /// <summary>続けて右へ動かすと、前の移動を数に入れて動く。</summary>
    [Fact]
    public async Task MoveTabRight_続けて動かす()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        await AddTabAsync(board);
        await AddTabAsync(board);
        var first = board.Tabs[0];

        Execute(board.MoveTabRightCommand, first);
        Execute(board.MoveTabRightCommand, first);
        // 操作は 1 つずつ順に行うので、後ろに入れた登録が終われば、動かした後の読み込みも終わっている
        await StashAsync(context, board, "x.txt");
        var tabs = await context.Mediator.QueryAsync(new GetTabsQuery());

        tabs.Select(t => t.Id).Should().HaveCount(3).And.EndWith(first.Id);
    }

    /// <summary>最初のタブは消さない。</summary>
    [Fact]
    public async Task DeleteTab_最初のタブは消さない()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);

        board.Tabs[0].CanDelete.Should().BeFalse();
        Execute(board.DeleteTabCommand, board.Tabs[0]);
        await Task.Delay(100);

        (await context.Mediator.QueryAsync(new GetTabsQuery())).Should().ContainSingle();
    }

    /// <summary>「よく使う」には、起動した項目が 📌 の印付きで並ぶ。外したり、登録したりはできない。</summary>
    [Fact]
    public async Task Frequent_起動した項目が印付きで並ぶ()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);
        var paths = await StashAsync(context, board, "a.txt");
        Execute(board.LaunchCommand, board.Tiles[0]);
        await WaitUntilAsync(() => context.Launcher.Launched.Count == 1);

        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Frequent));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        Execute(board.DropCommand, new StashDrop(0, [context.CreateFile("b.txt")], null));
        await WaitUntilAsync(() => board.Message.Value.Length > 0);

        TargetsOf(board).Should().Equal(paths);
        board.Tiles[0].IsPinned.Should().BeTrue();
        board.IsManualTab.Value.Should().BeFalse();
        ((ICommand)board.UnstashCommand).CanExecute(board.Tiles[0]).Should().BeFalse();
        ((ICommand)board.UnstashSelectedCommand).CanExecute(null).Should().BeFalse();
        board.Message.Value.Should().Be("このタブには登録できません。登録するタブの見出しへ落としてください。");
        (await context.TargetsAsync()).Should().Equal(paths);
    }

    /// <summary>「よく使う」の項目を起動でき、別のタブへ登録できる。</summary>
    [Fact]
    public async Task Frequent_の項目を起動しタブに追加する()
    {
        using var context = new StashTestContext();
        context.Index.Replace(IndexerService.AppsSource, [new(StashItemKind.App, @"shell:AppsFolder\One", "One", string.Empty)]);
        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Frequent));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);

        // 起動の後に読み直してマスを作り直すので、マスは先に取っておく(自動の項目の ID は読み直しても変わらない)
        var tile = board.Tiles[0];
        Execute(board.LaunchCommand, tile);
        await WaitUntilAsync(() => context.Launcher.Launched.Count == 1);
        Execute(board.Tabs[0].SendHereCommand, tile);
        // マスは作り直している間に空になることがあるので、数も確かめる
        await WaitUntilAsync(() => board.Tiles.Count > 0 && board.Tiles[0].IsPinned);

        context.Launcher.Launched.Should().Equal(@"shell:AppsFolder\One");
        (await context.TargetsAsync()).Should().Equal(@"shell:AppsFolder\One");
    }

    /// <summary>大文字と小文字だけが違う URL は別の項目として ID を振り、見出しへ落とした方を登録する。</summary>
    [Fact]
    public async Task Recent_大文字と小文字だけが違う_URL_を見分ける()
    {
        using var context = new StashTestContext();
        var now = DateTimeOffset.UtcNow;
        using (var connection = context.Database.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "INSERT INTO launch_log (target, launched_at, succeeded, kind, display_name) VALUES ('https://example.com/A', $older, 1, $kind, 'A'), ('https://example.com/a', $newer, 1, $kind, 'a');";
            command.Parameters.AddWithValue("$older", now.AddMinutes(-2).ToString("O"));
            command.Parameters.AddWithValue("$newer", now.AddMinutes(-1).ToString("O"));
            command.Parameters.AddWithValue("$kind", (int)StashItemKind.Url);
            command.ExecuteNonQuery();
        }

        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Recent));
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);
        var lower = board.Tiles.Single(t => t.Item?.Target == "https://example.com/a").Item!;
        var upper = board.Tiles.Single(t => t.Item?.Target == "https://example.com/A").Item!;
        Execute(board.TabDropCommand, new TabDrop(board.Tabs[0], [], lower.Id, null));
        await WaitUntilAsync(() => board.Message.Value.Length > 0);

        lower.Id.Should().NotBe(upper.Id);
        (await context.TargetsAsync()).Should().Equal("https://example.com/a");
    }

    /// <summary>「カテゴリ」は種類ごとに見出しを付け、行の終わりまで空きのマスで埋める。上下の矢印は空きのマスを飛ばす。</summary>
    [Fact]
    public async Task Category_種類ごとに分けて空きのマスを飛ばす()
    {
        using var context = new StashTestContext();
        context.Index.Replace(IndexerService.AppsSource, Enumerable.Range(1, 7)
            .Select(i => new IndexEntry(StashItemKind.App, $@"shell:AppsFolder\App{i}", $"App{i}", string.Empty))
            .ToList());
        using var board = await CreateLoadedBoardAsync(context);
        await StashAsync(context, board, "a.txt");

        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Category));
        await WaitUntilAsync(() => board.Groups.Count == 2);
        Execute(board.MoveSelectionCommand, 1);
        for (var i = 0; i < 5; i++)
            Execute(board.MoveSelectionCommand, 1);
        var end = board.SelectedIndex.Value;
        Execute(board.MoveSelectionCommand, board.Columns);
        var below = board.SelectedIndex.Value;
        Execute(board.MoveSelectionCommand, board.Columns);

        board.Groups.Select(g => (g.Title, g.Tiles.Count)).Should().Equal(("アプリ", 12), ("ファイル", 6));
        end.Should().Be(5);
        below.Should().Be(6, "真下が空きなら、その行の最後の項目を選ぶ");
        board.SelectedIndex.Value.Should().Be(12);
        board.Tiles[12].Item!.DisplayName.Should().Be("a.txt");
    }

    /// <summary>自動のタブを読み直して選んでいた位置に別の項目が入っても、選んでいた項目を選び続ける。</summary>
    [Fact]
    public async Task RefreshAutoTab_選んでいた項目を選び続ける()
    {
        using var context = new StashTestContext();
        context.Index.Replace(IndexerService.AppsSource, [new(StashItemKind.App, @"shell:AppsFolder\B", "B", string.Empty)]);
        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Category));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        Execute(board.MoveSelectionCommand, 1);
        board.SelectedIndex.Value.Should().Be(0);

        context.Index.Replace(IndexerService.AppsSource,
            [new(StashItemKind.App, @"shell:AppsFolder\A", "A", string.Empty), new(StashItemKind.App, @"shell:AppsFolder\B", "B", string.Empty)]);
        board.RefreshAutoTab();
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);

        board.Tiles[board.SelectedIndex.Value].Item!.Target.Should().Be(@"shell:AppsFolder\B");
    }

    /// <summary>Ctrl + Tab は端で反対側へ回り、Ctrl + 数字はその位置のタブを開く。</summary>
    [Fact]
    public async Task CycleTab_端で回る()
    {
        using var context = new StashTestContext();
        using var board = await CreateLoadedBoardAsync(context);

        Execute(board.CycleTabCommand, -1);
        var last = board.CurrentTab.Value.Kind;
        Execute(board.SelectTabAtCommand, 1);
        var second = board.CurrentTab.Value.Kind;
        Execute(board.CycleTabCommand, 1);
        Execute(board.CycleTabCommand, 1);
        Execute(board.CycleTabCommand, 1);

        last.Should().Be(TabKind.Category);
        second.Should().Be(TabKind.Frequent);
        board.CurrentTab.Value.Id.Should().Be(StashDatabase.DefaultTabId);
        // 切り替えるたびの読み込みが終わってから片付ける。後ろに登録を 1 つ入れ、それが終われば、先の読み込みも済んでいる
        Execute(board.DropCommand, new StashDrop(0, [context.CreateFile("a.txt")], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
    }

    /// <summary>フォルダを展開し、矢印で選んで下のフォルダへ入り、戻る。最初のフォルダで戻ると閉じる。</summary>
    [Fact]
    public async Task Expand_フォルダの中を辿って閉じる()
    {
        using var context = new StashTestContext();
        var folder = context.CreateFolder("Docs");
        var sub = Directory.CreateDirectory(Path.Combine(folder, "Sub")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), string.Empty);
        File.WriteAllText(Path.Combine(sub, "b.txt"), string.Empty);
        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.DropCommand, new StashDrop(0, [folder], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        Execute(board.MoveSelectionCommand, 1);

        Execute(board.ExpandSelectedCommand, Unit.Default);
        var expansion = board.Tiles[0].Expansion.Value!;
        await WaitUntilAsync(() => expansion.Entries.Count == 2);
        var names = expansion.Entries.Select(e => e.Name).ToList();
        var gridKeys = ((ICommand)board.MoveSelectionCommand).CanExecute(1);
        Execute(board.ExpansionEnterCommand, Unit.Default);
        await WaitUntilAsync(() => expansion.Title.Value == "Sub" && expansion.Entries.Count == 1);
        var inner = expansion.Entries[0].Name;
        Execute(board.ExpansionBackCommand, Unit.Default);
        await WaitUntilAsync(() => expansion.Title.Value == "Docs" && expansion.Entries.Count == 2);
        Execute(board.ExpansionMoveCommand, 1);
        var selected = expansion.SelectedIndex.Value;
        Execute(board.ExpansionBackCommand, Unit.Default);

        names.Should().Equal("Sub", "a.txt");
        gridKeys.Should().BeFalse("展開している間は、矢印キーを展開した一覧に使う");
        inner.Should().Be("b.txt");
        selected.Should().Be(1);
        board.Tiles[0].IsExpanded.Value.Should().BeFalse();
        board.Tiles[0].Expansion.Value.Should().BeNull();
        ((ICommand)board.MoveSelectionCommand).CanExecute(1).Should().BeTrue();
    }

    /// <summary>自動のタブを読み直しても、展開した中身を同じ項目の新しいマスへ引き継ぐ。</summary>
    [Fact]
    public async Task RefreshAutoTab_展開した中身を引き継ぐ()
    {
        using var context = new StashTestContext();
        var folder = context.CreateFolder("Docs");
        File.WriteAllText(Path.Combine(folder, "a.txt"), string.Empty);
        context.Index.Replace(IndexerService.DesktopSource, [new(StashItemKind.Folder, folder, "Docs", string.Empty)]);
        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.SelectTabCommand, board.Tabs.Single(t => t.Kind == TabKind.Category));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        var tile = board.Tiles.Single(t => t.Item?.Target == folder);
        Execute(board.HoverCommand, tile);
        var expansion = tile.Expansion.Value!;
        await WaitUntilAsync(() => expansion.Entries.Count == 1);

        context.Index.Replace(IndexerService.AppsSource, [new(StashItemKind.App, @"shell:AppsFolder\A", "A", string.Empty)]);
        board.RefreshAutoTab();
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);

        var rebuilt = board.Tiles.Single(t => t.Item?.Target == folder);
        rebuilt.Should().NotBeSameAs(tile);
        rebuilt.Expansion.Value.Should().BeSameAs(expansion);
        rebuilt.IsExpanded.Value.Should().BeTrue();
        expansion.Entries.Should().ContainSingle();
    }

    /// <summary>マウスを乗せて別のマスを展開しても、キーは選んでいるマスに向けたままにする。そのマスを選ぶと、展開した一覧がキーを受け取る。</summary>
    [Fact]
    public async Task Hover_選んでいないマスの展開はキーを取らない()
    {
        using var context = new StashTestContext();
        var first = context.CreateFolder("First");
        var second = context.CreateFolder("Second");
        File.WriteAllText(Path.Combine(second, "a.txt"), string.Empty);
        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.DropCommand, new StashDrop(0, [first], null));
        Execute(board.DropCommand, new StashDrop(1, [second], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 2);
        board.SelectedIndex.Value = 0;

        Execute(board.HoverCommand, board.Tiles[1]);
        var expansion = board.Tiles[1].Expansion.Value!;
        await WaitUntilAsync(() => expansion.Entries.Count == 1);

        ((ICommand)board.ExpansionLaunchCommand).CanExecute(Unit.Default).Should().BeFalse();
        ((ICommand)board.LaunchSelectedCommand).CanExecute(Unit.Default).Should().BeTrue();

        Execute(board.MoveSelectionCommand, 1);
        ((ICommand)board.ExpansionLaunchCommand).CanExecute(Unit.Default).Should().BeTrue();
        ((ICommand)board.LaunchSelectedCommand).CanExecute(Unit.Default).Should().BeFalse();
    }

    /// <summary>展開した一覧のファイルを開くと、起動して閉じる。</summary>
    [Fact]
    public async Task Expand_ファイルを開くと閉じる()
    {
        using var context = new StashTestContext();
        var folder = context.CreateFolder("Docs");
        var file = Path.Combine(folder, "a.txt");
        File.WriteAllText(file, string.Empty);
        using var board = await CreateLoadedBoardAsync(context);
        Execute(board.DropCommand, new StashDrop(0, [folder], null));
        await WaitUntilAsync(() => TargetsOf(board).Count == 1);
        var launched = 0;
        using var subscription = board.Launched.Subscribe(_ => launched++);

        Execute(board.HoverCommand, board.Tiles[0]);
        var expansion = board.Tiles[0].Expansion.Value!;
        await WaitUntilAsync(() => expansion.Entries.Count == 1);
        Execute(board.ExpansionLaunchCommand, Unit.Default);
        await WaitUntilAsync(() => launched == 1);

        context.Launcher.Launched.Should().Equal(file);
        board.Tiles[0].IsExpanded.Value.Should().BeFalse();
    }

    /// <summary>
    /// キーを使える状態のグリッドを作り、読み込む。この後は、テストもグリッドも 1 つずつ順に動く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>グリッド。</returns>
    private static async Task<StashBoardViewModel> CreateLoadedBoardAsync(StashTestContext context)
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        var board = new StashBoardViewModel(context.Mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);
        await Task.Yield();
        await board.LoadAsync();
        return board;
    }

    /// <summary>
    /// タブを足し、開くまで待つ。
    /// </summary>
    /// <param name="board">グリッド。</param>
    /// <returns>足したタブ。</returns>
    private static async Task<TabViewModel> AddTabAsync(StashBoardViewModel board)
    {
        var count = board.Tabs.Count;
        Execute(board.AddTabCommand, Unit.Default);
        await WaitUntilAsync(() => board.Tabs.Count == count + 1 && board.CurrentTab.Value.IsEditing.Value);
        var tab = board.CurrentTab.Value;
        Execute(board.CancelRenameCommand, tab);
        return tab;
    }

    /// <summary>
    /// ファイルを作って今のタブに登録し、読み込みを待つ。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="board">グリッド。</param>
    /// <param name="names">ファイル名。</param>
    /// <returns>登録したファイルのパス(並び順)。</returns>
    private static async Task<List<string>> StashAsync(StashTestContext context, StashBoardViewModel board, params string[] names)
    {
        var paths = names.Select(context.CreateFile).ToList();
        Execute(board.DropCommand, new StashDrop(0, paths, null));
        await WaitUntilAsync(() => TargetsOf(board).Count == names.Length);
        return paths;
    }

    /// <summary>
    /// タブの一覧が条件を満たすまで待つ。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="condition">条件。</param>
    /// <returns>タブの一覧。</returns>
    private static async Task<IReadOnlyList<StashTab>> WaitForTabsAsync(StashTestContext context, Func<IReadOnlyList<StashTab>, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var tabs = await context.Mediator.QueryAsync(new GetTabsQuery());
            if (condition(tabs))
                return tabs;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }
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
    /// 条件が満たされるまで待つ。10 秒で打ち切る。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <returns>待ち終わり。</returns>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Check(condition))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }

        // 続きの処理(リンク切れの確認など)が終わるのを少し待つ
        await Task.Delay(30);
    }

    /// <summary>
    /// 条件を確かめる。マスやタブの一覧を作り直している最中に読んで失敗したときは、まだ満たされていないと見なす。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <returns>満たされていれば true。</returns>
    private static bool Check(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
