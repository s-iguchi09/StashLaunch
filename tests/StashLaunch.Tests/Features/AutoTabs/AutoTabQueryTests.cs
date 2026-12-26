using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.AutoTabs;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Persistence;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Features.AutoTabs;

/// <summary>
/// 自動のタブ(よく使う、履歴、カテゴリ)の読み取りと、起動の記録の掃除のテスト。
/// </summary>
public class AutoTabQueryTests
{
    /// <summary>起動した回数の多い順に並べ、同じ回数なら最後の起動が新しい方を先にする。足りなければアプリで埋める。</summary>
    [Fact]
    public async Task Frequent_回数の多い順に並べアプリで埋める()
    {
        using var context = new StashTestContext();
        var a = context.CreateFile("a.txt");
        var b = context.CreateFile("b.txt");
        var c = context.CreateFile("c.txt");
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [b], 0));
        var now = DateTimeOffset.UtcNow;
        Log(context, a, now.AddHours(-3), StashItemKind.File, "a.txt");
        Log(context, b, now.AddHours(-2), StashItemKind.File, "b.txt");
        Log(context, b, now.AddHours(-1), StashItemKind.File, "b.txt");
        Log(context, c, now.AddMinutes(-30), StashItemKind.File, "c.txt");
        Log(context, a, now.AddMinutes(-10), StashItemKind.File, "a.txt");
        Log(context, c, now.AddMinutes(-5), StashItemKind.File, "c.txt", succeeded: false);
        Log(context, c, now.AddDays(-100), StashItemKind.File, "c.txt");
        context.Index.Replace(IndexerService.AppsSource,
        [
            new(StashItemKind.App, @"shell:AppsFolder\One", "One", string.Empty),
            new(StashItemKind.App, @"shell:AppsFolder\Two", "Two", string.Empty),
        ]);

        var items = await context.Mediator.QueryAsync(new GetFrequentItemsQuery(4));

        items.Select(item => item.Name).Should().Equal("a.txt", "b.txt", "c.txt", "One");
        items.Select(item => item.IsStashed).Should().Equal(false, true, false, false);
    }

    /// <summary>記録が無くても、スタートメニューのアプリが並ぶ。</summary>
    [Fact]
    public async Task Frequent_記録が無ければアプリを並べる()
    {
        using var context = new StashTestContext();
        context.Index.Replace(IndexerService.AppsSource, [new(StashItemKind.App, @"shell:AppsFolder\One", "One", string.Empty)]);

        var items = await context.Mediator.QueryAsync(new GetFrequentItemsQuery(18));

        items.Should().ContainSingle().Which.Kind.Should().Be(StashItemKind.App);
    }

    /// <summary>新しい順に並べ、同じ対象は 1 つにする。種類と名前の無い古い記録は、対象の形から決める(URL はホスト名)。</summary>
    [Fact]
    public async Task Recent_新しい順に同じ対象を1つにする()
    {
        using var context = new StashTestContext();
        var now = DateTimeOffset.UtcNow;
        Log(context, @"C:\Work\a.txt", now.AddHours(-3), StashItemKind.File, "a.txt");
        Log(context, "https://example.com/", now.AddHours(-2), null, null);
        Log(context, @"C:\WORK\A.TXT", now.AddHours(-1), StashItemKind.File, "a.txt");
        Log(context, @"C:\Work\Folder", now.AddMinutes(-30), null, null);

        var items = await context.Mediator.QueryAsync(new GetRecentItemsQuery(10));

        items.Select(item => (item.Kind, item.Name)).Should().Equal(
            (StashItemKind.Folder, "Folder"),
            (StashItemKind.File, "a.txt"),
            (StashItemKind.Url, "example.com"));
    }

    /// <summary>記録した順と起動した日時の順が違っても、起動した日時の順で数える。</summary>
    [Fact]
    public async Task 記録の順ではなく起動した日時の順で読む()
    {
        using var context = new StashTestContext();
        var now = DateTimeOffset.UtcNow;
        Log(context, @"C:\Work\new.txt", now.AddMinutes(-1), StashItemKind.File, "new.txt");
        Log(context, @"C:\Work\old.txt", now.AddMinutes(-2), StashItemKind.File, "old.txt");

        var recent = await context.Mediator.QueryAsync(new GetRecentItemsQuery(10));
        var frequent = await context.Mediator.QueryAsync(new GetFrequentItemsQuery(2));

        recent.Select(item => item.Name).Should().Equal("new.txt", "old.txt");
        frequent.Select(item => item.Name).Should().Equal("new.txt", "old.txt");
    }

    /// <summary>登録した項目と索引を合わせ、種類ごとに名前の順で並べる。同じ対象は 1 つにする。</summary>
    [Fact]
    public async Task Category_種類ごとに名前の順で並べる()
    {
        using var context = new StashTestContext();
        var file = context.CreateFile("b.txt");
        var folder = context.CreateFolder("Docs");
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [file, folder, "https://example.com/"], 0));
        context.Index.Replace(IndexerService.AppsSource,
        [
            new(StashItemKind.App, @"shell:AppsFolder\Zeta", "Zeta", string.Empty),
            new(StashItemKind.App, @"shell:AppsFolder\alpha", "alpha", string.Empty),
        ]);
        context.Index.Replace(IndexerService.DesktopSource, [new(StashItemKind.File, file, "b.txt", string.Empty)]);

        var items = await context.Mediator.QueryAsync(new GetCategoryItemsQuery());

        items.Select(item => (item.Group, item.Name)).Should().Equal(
            ("アプリ", "alpha"),
            ("アプリ", "Zeta"),
            ("フォルダ", "Docs"),
            ("ファイル", "b.txt"),
            ("URL", "example.com"));
        items.Single(item => item.Name == "b.txt").IsStashed.Should().BeTrue();
    }

    /// <summary>保持期間を過ぎた記録だけを消す。</summary>
    [Fact]
    public async Task Prune_古い記録だけを消す()
    {
        using var context = new StashTestContext();
        var now = DateTimeOffset.UtcNow;
        Log(context, "old", now - LaunchLogRows.Retention - TimeSpan.FromHours(1), null, null);
        Log(context, "new", now - LaunchLogRows.Retention + TimeSpan.FromHours(1), null, null);

        var removed = await context.Mediator.SendAsync(new PruneLaunchLogCommand());

        removed.Should().Be(1);
        using var connection = context.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT target FROM launch_log;";
        command.ExecuteScalar().Should().Be("new");
    }

    /// <summary>保持期間ちょうどの記録は数え、消さない。わずかでも過ぎた記録は数えず、消す。</summary>
    [Fact]
    public async Task 保持期間の境目()
    {
        using var context = new StashTestContext();
        var time = new FixedTime(new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero));
        var limit = time.GetUtcNow() - LaunchLogRows.Retention;
        Log(context, @"C:\on.txt", limit, StashItemKind.File, "on");
        Log(context, @"C:\over.txt", limit.AddTicks(-1), StashItemKind.File, "over");

        (await new GetRecentItemsQueryHandler(context.Database, context.Index, time).HandleAsync(new(10), default)).Select(item => item.Name).Should().Equal("on");
        (await new GetFrequentItemsQueryHandler(context.Database, context.Index, time).HandleAsync(new(10), default)).Select(item => item.Name).Should().Equal("on");
        (await new PruneLaunchLogCommandHandler(context.Database, time).HandleAsync(new(), default)).Should().Be(1);
        (await new PruneLaunchLogCommandHandler(context.Database, time).HandleAsync(new(), default)).Should().Be(0);
    }

    /// <summary>並べる数が 0 なら空で、数を超えて返さない。</summary>
    /// <param name="count">並べる数。</param>
    /// <param name="expected">返る数。</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    public async Task 並べる数の境目(int count, int expected)
    {
        using var context = new StashTestContext();
        Log(context, @"C:\a.txt", DateTimeOffset.UtcNow.AddMinutes(-2), StashItemKind.File, "a");
        Log(context, @"C:\b.txt", DateTimeOffset.UtcNow.AddMinutes(-1), StashItemKind.File, "b");

        (await context.Mediator.QueryAsync(new GetRecentItemsQuery(count))).Should().HaveCount(expected);
        (await context.Mediator.QueryAsync(new GetFrequentItemsQuery(count))).Should().HaveCount(expected);
    }

    /// <summary>
    /// 決めた時刻を返す時計。
    /// </summary>
    /// <param name="now">返す時刻。</param>
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        /// <summary>
        /// 決めた時刻を返す。
        /// </summary>
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>
    /// 起動の記録を書く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="target">対象。</param>
    /// <param name="at">起動した日時。</param>
    /// <param name="kind">種類。古い記録なら <see langword="null"/>。</param>
    /// <param name="name">名前。古い記録なら <see langword="null"/>。</param>
    /// <param name="succeeded">起動できたかどうか。</param>
    private static void Log(StashTestContext context, string target, DateTimeOffset at, StashItemKind? kind, string? name, bool succeeded = true)
    {
        using var connection = context.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO launch_log (target, launched_at, succeeded, kind, display_name) VALUES ($target, $at, $succeeded, $kind, $name);";
        command.Parameters.AddWithValue("$target", target);
        command.Parameters.AddWithValue("$at", at.ToString("O"));
        command.Parameters.AddWithValue("$succeeded", succeeded ? 1 : 0);
        command.Parameters.AddWithValue("$kind", kind is { } k ? (int)k : DBNull.Value);
        command.Parameters.AddWithValue("$name", (object?)name ?? DBNull.Value);
        command.ExecuteNonQuery();
    }
}
