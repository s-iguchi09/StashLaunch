using Microsoft.Data.Sqlite;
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
