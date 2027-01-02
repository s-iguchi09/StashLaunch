using Microsoft.Data.Sqlite;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;
using System.Diagnostics;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// 並び順を変えるコマンドを組み合わせても、データの決まりが崩れないことと、大量の項目での速さのテスト。
/// </summary>
public class StashConsistencyTests
{
    /// <summary>どの順に操作しても、並び順は 0 からの連番のままで、同じタブに同じ対象は1つだけになる。</summary>
    /// <param name="seed">乱数の種。落ちたときに同じ操作を繰り返せるよう固定する。</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task 操作を組み合わせても並び順が崩れない(int seed)
    {
        using var context = new StashTestContext();
        var random = new Random(seed);
        var removed = new Stack<Func<Task>>();
        var tabs = new List<long> { StashDatabase.DefaultTabId };
        long Tab() => tabs[random.Next(tabs.Count)];
        async Task<long> ItemAsync()
        {
            var items = await context.Mediator.QueryAsync(new GetTabItemsQuery(Tab()));
            return items.Count == 0 ? 999_999 : items[random.Next(items.Count)].Id;
        }

        for (var step = 0; step < 200; step++)
        {
            var operation = random.Next(10);
            switch (operation)
            {
                case 0 or 1 or 2:
                    var targets = Enumerable.Range(0, random.Next(1, 4)).Select(_ => $@"C:\none\{(random.Next(2) == 0 ? "f" : "F")}{random.Next(12)}.txt").ToList();
                    await context.Mediator.SendAsync(new StashItemsCommand(Tab(), targets, random.Next(-1, 15)));
                    break;
                case 3:
                    await context.Mediator.SendAsync(new ReorderItemCommand(await ItemAsync(), random.Next(4) == 0 ? int.MinValue : random.Next(-1, 15)));
                    break;
                case 4:
                    if (await context.Mediator.SendAsync(new UnstashItemCommand(await ItemAsync())) is { } item)
                        removed.Push(() => context.Mediator.SendAsync(new RestoreItemCommand(item)).AsTask());
                    break;
                case 5:
                    await context.Mediator.SendAsync(new MoveItemToTabCommand(await ItemAsync(), Tab()));
                    break;
                case 6:
                    var cleared = Tab();
                    var items = await context.Mediator.SendAsync(new ClearTabCommand(cleared));
                    removed.Push(() => context.Mediator.SendAsync(new RestoreItemsCommand(cleared, items)).AsTask());
                    break;
                case 7:
                    await context.Mediator.SendAsync(tabs.Count < 4 ? new AddTabCommand(string.Empty) : new AddTabCommand("余り"));
                    break;
                case 8:
                    if (Tab() is var deleting && deleting != StashDatabase.DefaultTabId && await context.Mediator.SendAsync(new DeleteTabCommand(deleting)) is { } deleted)
                    {
                        // 削除したタブの項目は戻せないので、履歴はタブを元に戻す操作だけにする
                        removed.Clear();
                        removed.Push(() => context.Mediator.SendAsync(new RestoreTabCommand(deleted)).AsTask());
                    }

                    break;
                default:
                    if (removed.TryPop(out var restore))
                        await restore();
                    else
                        await context.Mediator.SendAsync(new ReorderTabCommand(Tab(), random.Next(-1, 9)));
                    break;
            }

            tabs = (await context.Mediator.QueryAsync(new GetTabsQuery())).Select(tab => tab.Id).ToList();
            AssertConsistent(context.Database, $"種 {seed}、{step}回目の操作 {operation} の後");
        }
    }

    /// <summary>存在しないタブへの登録は失敗し、存在しない項目や存在しないタブへの移動は何も変えない。</summary>
    [Fact]
    public async Task 存在しないタブや項目への操作は何も変えない()
    {
        using var context = new StashTestContext();
        await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, [@"C:\none\a.txt", @"C:\NONE\A.TXT"], 0));
        var item = (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Should().ContainSingle().Subject;

        var stash = async () => await context.Mediator.SendAsync(new StashItemsCommand(99, [@"C:\none\b.txt"], 0));

        await stash.Should().ThrowAsync<SqliteException>();
        (await context.Mediator.SendAsync(new MoveItemToTabCommand(item.Id, 99))).Should().BeFalse();
        (await context.Mediator.SendAsync(new MoveItemToTabCommand(999, StashDatabase.DefaultTabId))).Should().BeFalse();
        (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Should().Equal(item);
    }

    /// <summary>2,000件を一度に登録しても終わらなくならず、渡した順に並ぶ。上限は、遅い PC を見込んで緩くしている。</summary>
    [Fact]
    public async Task 大量に登録しても時間がかかりすぎない()
    {
        using var context = new StashTestContext();
        var targets = Enumerable.Range(0, 2000).Select(i => $@"C:\none\{i}.txt").ToList();
        var watch = Stopwatch.StartNew();

        var added = await context.Mediator.SendAsync(new StashItemsCommand(StashDatabase.DefaultTabId, targets, 0));
        var first = (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId)))[0];
        await context.Mediator.SendAsync(new ReorderItemCommand(first.Id, int.MaxValue));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15));
        added.Should().Be(2000);
        (await context.TargetsAsync()).Should().Equal([.. targets.Skip(1), targets[0]]);
    }

    /// <summary>
    /// データの決まりを確かめる。
    /// </summary>
    /// <param name="database">データベース。</param>
    /// <param name="because">落ちたときに出す、どの操作の後か。</param>
    private static void AssertConsistent(StashDatabase database, string because)
    {
        using var connection = database.Open();
        long Count(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM ({sql});";
            return (long)command.ExecuteScalar()!;
        }

        Count("SELECT tab_id FROM items GROUP BY tab_id HAVING MIN(position) <> 0 OR MAX(position) <> COUNT(*) - 1 OR COUNT(DISTINCT position) <> COUNT(*)").Should().Be(0, because);
        Count("SELECT 1 FROM tabs GROUP BY 'all' HAVING MIN(position) <> 0 OR MAX(position) <> COUNT(*) - 1 OR COUNT(DISTINCT position) <> COUNT(*)").Should().Be(0, because);
        Count("SELECT 1 FROM items GROUP BY tab_id, LOWER(target) HAVING COUNT(*) > 1").Should().Be(0, because);
        Count("SELECT 1 FROM items WHERE tab_id NOT IN (SELECT id FROM tabs)").Should().Be(0, because);
    }
}
