using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Persistence;
using StashLaunch.Tests.Features.StashBoard;
using System.ComponentModel;

namespace StashLaunch.Tests.Features.ItemExecution;

/// <summary>
/// <see cref="LaunchItemCommandHandler"/> のテスト。
/// </summary>
public class LaunchItemCommandTests
{
    /// <summary>開けたら成功を返し、起動ログに記録する。</summary>
    [Fact]
    public async Task 開けたら記録する()
    {
        using var context = new StashTestContext();
        var item = await StashAsync(context, context.CreateFile("a.txt"));

        var result = await context.Mediator.SendAsync(new LaunchItemCommand(item));

        result.Should().Be(LaunchResult.Success);
        context.Launcher.Launched.Should().Equal(item.Target);
        LogRows(context).Should().Equal((item.Target, 1L));
    }

    /// <summary>登録していない項目も、種類と名前を起動ログに記録する。項目の ID は空にする。</summary>
    [Fact]
    public async Task 登録していない項目も種類と名前を記録する()
    {
        using var context = new StashTestContext();
        var item = new StashItem(-1, 0, StashItemKind.Url, "https://example.com/", "例", 0);

        await context.Mediator.SendAsync(new LaunchItemCommand(item));

        using var connection = context.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT item_id IS NULL, kind, display_name FROM launch_log;";
        using var reader = command.ExecuteReader();
        reader.Read().Should().BeTrue();
        reader.GetInt64(0).Should().Be(1L);
        reader.GetInt64(1).Should().Be((long)StashItemKind.Url);
        reader.GetString(2).Should().Be("例");
    }

    /// <summary>見つからない対象は開こうとせず、見つからないことを返す。</summary>
    [Fact]
    public async Task 見つからない対象は開かない()
    {
        using var context = new StashTestContext();
        var path = context.CreateFile("a.txt");
        var item = await StashAsync(context, path);
        System.IO.File.Delete(path);

        var result = await context.Mediator.SendAsync(new LaunchItemCommand(item));

        result.Succeeded.Should().BeFalse();
        result.IsMissing.Should().BeTrue();
        context.Launcher.Launched.Should().BeEmpty();
        LogRows(context).Should().Equal((item.Target, 0L));
    }

    /// <summary>UAC の確認を取り消したときや、関連付けの無いときも、例外にせず理由を返して記録する。</summary>
    /// <param name="isCancel">UAC の取り消しかどうか。</param>
    /// <param name="reason">返る理由。</param>
    [Theory]
    [InlineData(true, "起動が取り消されました。")]
    [InlineData(false, "開けない")]
    public async Task 起動の例外を理由にして返す(bool isCancel, string reason)
    {
        using var context = new StashTestContext();
        var item = await StashAsync(context, context.CreateFile("a.txt"));
        context.Launcher.Failure = isCancel ? new Win32Exception(1223) : new InvalidOperationException("開けない");

        (await context.Mediator.SendAsync(new LaunchItemCommand(item))).Should().Be(new LaunchResult(false, false, reason));

        LogRows(context).Should().Equal((item.Target, 0L));
    }

    /// <summary>起動ログに書けなくても、開けたことを返す。</summary>
    [Fact]
    public async Task 記録できなくても起動の結果を返す()
    {
        using var context = new StashTestContext();
        var item = await StashAsync(context, context.CreateFile("a.txt"));
        using (var connection = context.Database.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "DROP TABLE launch_log;";
            command.ExecuteNonQuery();
        }

        (await context.Mediator.SendAsync(new LaunchItemCommand(item))).Should().Be(LaunchResult.Success);
        context.Launcher.Launched.Should().Equal(item.Target);
    }

    /// <summary>開けなかったときは、理由を返す。</summary>
    [Fact]
    public async Task 開けなかったら理由を返す()
    {
        using var context = new StashTestContext();
        var item = await StashAsync(context, context.CreateFile("a.unknown-extension"));
        context.Launcher.Failure = new Win32Exception(1155, "関連付けられたアプリがありません。");

        var result = await context.Mediator.SendAsync(new LaunchItemCommand(item));

        result.Succeeded.Should().BeFalse();
        result.IsMissing.Should().BeFalse();
        result.Reason.Should().Be("関連付けられたアプリがありません。");
    }

    /// <summary>起動の成否にかかわらず、対象のパスをログに書かない。</summary>
    /// <param name="error">起動のときのエラー番号。0 なら成功。</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1155)]
    [InlineData(1223)]
    public async Task 対象のパスをログに書かない(int error)
    {
        using var context = new StashTestContext();
        var item = await StashAsync(context, context.CreateFile("secret.txt"));
        context.Launcher.Failure = error == 0 ? null : new Win32Exception(error, $"'{item.Target}' を開けません。");
        var logger = new ListLogger();
        var handler = new LaunchItemCommandHandler(context.Launcher, context.Database, TimeProvider.System, logger);

        await handler.HandleAsync(new LaunchItemCommand(item), CancellationToken.None);

        logger.Lines.Should().ContainSingle().Which.Should().Contain(item.LogName).And.NotContain("secret.txt");
    }

    /// <summary>
    /// 書かれたログを、例外も含めて覚えておくロガー。
    /// </summary>
    private sealed class ListLogger : ILogger<LaunchItemCommandHandler>
    {
        /// <summary>書かれたログ。</summary>
        public List<string> Lines { get; } = [];

        /// <summary>
        /// 範囲は扱わない。
        /// </summary>
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <summary>
        /// すべての段階を受け取る。
        /// </summary>
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <summary>
        /// ログを 1 件覚える。
        /// </summary>
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add($"{formatter(state, exception)} {exception}");
    }

    /// <summary>
    /// 対象を登録し、その項目を返す。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="target">対象。</param>
    /// <returns>登録した項目。</returns>
    private static async Task<StashItem> StashAsync(StashTestContext context, string target)
    {
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [target], 0));
        return (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Single();
    }

    /// <summary>
    /// 起動ログの行を読む。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <returns>対象と成否の一覧。</returns>
    private static List<(string Target, long Succeeded)> LogRows(StashTestContext context)
    {
        using var connection = context.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT target, succeeded FROM launch_log ORDER BY id;";
        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<(string, long)>();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetInt64(1)));
        return rows;
    }
}
