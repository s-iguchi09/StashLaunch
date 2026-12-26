using Microsoft.Data.Sqlite;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Persistence;
using StashLaunch.Tests.Features.StashBoard;
using System.Diagnostics;
using System.IO;

namespace StashLaunch.Tests.Shared.Persistence;

/// <summary>
/// <see cref="StashDatabase"/> の、壊れたファイル、途中の失敗、同時の利用のテスト。
/// </summary>
public class StashDatabaseFaultTests
{
    /// <summary>データベースではないファイルは、中身を変えずに断り、握ったままにしない。</summary>
    [Fact]
    public void Initialize_壊れたファイルを変えずに断る()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "stash.db");
        var content = string.Concat(Enumerable.Repeat("これはデータベースではない。", 100));
        File.WriteAllText(file, content);

        var act = new StashDatabase(file).Initialize;

        act.Should().Throw<SqliteException>();
        File.ReadAllText(file).Should().Be(content);
        using var exclusive = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    /// <summary>版を上げる途中で失敗したら上げる前の状態に戻り、原因が無くなれば上げ直せる。</summary>
    [Fact]
    public void Initialize_途中で失敗したら元に戻しやり直せる()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "stash.db");
        using (var connection = Connect(file))
            Execute(connection, """
                CREATE TABLE tabs (id INTEGER PRIMARY KEY, name TEXT NOT NULL, position INTEGER NOT NULL);
                CREATE TABLE items (id INTEGER PRIMARY KEY AUTOINCREMENT, tab_id INTEGER NOT NULL REFERENCES tabs(id) ON DELETE CASCADE, kind INTEGER NOT NULL, target TEXT NOT NULL, display_name TEXT NOT NULL, position INTEGER NOT NULL, created_at TEXT NOT NULL);
                CREATE TABLE launch_log (id INTEGER PRIMARY KEY, item_id INTEGER, target TEXT NOT NULL, launched_at TEXT NOT NULL, succeeded INTEGER NOT NULL);
                INSERT INTO tabs VALUES (1, 'Stash', 0);
                CREATE TABLE tab_id_sequence (blocker INTEGER);
                PRAGMA user_version = 1;
                """);
        var database = new StashDatabase(file);

        database.Invoking(d => d.Initialize()).Should().Throw<SqliteException>();
        using (var connection = Connect(file))
        {
            Scalar(connection, "PRAGMA user_version;").Should().Be(1L);
            Scalar(connection, "SELECT COUNT(*) FROM pragma_table_info('launch_log') WHERE name = 'kind';").Should().Be(0L);
            Execute(connection, "DROP TABLE tab_id_sequence;");
        }

        database.Initialize();

        using var reopened = database.Open();
        Scalar(reopened, "PRAGMA user_version;").Should().Be((long)StashDatabase.SchemaVersion);
        Scalar(reopened, "SELECT name FROM tabs;").Should().Be("Stash");
    }

    /// <summary>初めて開くのが同時になっても、スキーマは 1 回だけ作る。</summary>
    [Fact]
    public async Task Open_初めて開くのが同時でも一度だけ作る()
    {
        using var directory = new TemporaryDirectory();
        var database = new StashDatabase(Path.Combine(directory.Path, "stash.db"));

        await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => database.Open().Dispose())));

        using var connection = database.Open();
        Scalar(connection, "SELECT COUNT(*) FROM tabs;").Should().Be(1L);
    }

    /// <summary>ほかの接続が書き込み中でも、読み取りは待たず、短い書き込みは待って成功し、長ければ数秒であきらめる。</summary>
    [Fact]
    public async Task 書き込み中の接続があっても長く待たない()
    {
        using var context = new StashTestContext();
        using var other = context.Database.Open();
        var watch = Stopwatch.StartNew();
        using (other.BeginTransaction())
        {
            (await context.Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Should().BeEmpty();
            watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));

            var add = async () => await context.Mediator.SendAsync(new AddTabCommand("長い"));
            await add.Should().ThrowAsync<SqliteException>();
            watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(12), "30 秒の既定値のままだと、変更の待ち行列が止まり続けるため");
        }

        var transaction = other.BeginTransaction();
        var waiting = context.Mediator.SendAsync(new AddTabCommand("短い")).AsTask();
        await Task.Delay(300);
        transaction.Dispose();
        (await waiting).Name.Should().Be("短い");
    }

    /// <summary>
    /// スキーマをそろえずに、ファイルを開く。
    /// </summary>
    /// <param name="file">ファイル。</param>
    /// <returns>接続。</returns>
    private static SqliteConnection Connect(string file)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>
    /// 結果を返さない SQL を実行する。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="sql">SQL。</param>
    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// 値を 1 つ返す SQL を実行する。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="sql">SQL。</param>
    /// <returns>値。</returns>
    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
