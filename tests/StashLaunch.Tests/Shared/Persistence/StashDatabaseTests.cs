using Microsoft.Data.Sqlite;
using StashLaunch.Shared.Persistence;
using System.IO;

namespace StashLaunch.Tests.Shared.Persistence;

/// <summary>
/// <see cref="StashDatabase"/> のテスト。
/// </summary>
public class StashDatabaseTests
{
    /// <summary>初めて開くと、最新の版のスキーマと「Stash」タブを作り、WAL にする。</summary>
    [Fact]
    public void Initialize_新しいファイルにスキーマを作る()
    {
        using var directory = new TemporaryDirectory();
        var database = new StashDatabase(Path.Combine(directory.Path, "sub", "stash.db"));

        database.Initialize();

        using var connection = database.Open();
        Scalar(connection, "PRAGMA user_version;").Should().Be((long)StashDatabase.SchemaVersion);
        Scalar(connection, "PRAGMA journal_mode;").Should().Be("wal");
        Scalar(connection, "SELECT name FROM tabs WHERE id = 1;").Should().Be("Stash");
        Scalar(connection, "PRAGMA foreign_keys;").Should().Be(1L);
    }

    /// <summary>先に初期化しなくても、最初に開くときにスキーマを作る。</summary>
    [Fact]
    public void Open_初期化していなければスキーマを作る()
    {
        using var directory = new TemporaryDirectory();
        var database = new StashDatabase(Path.Combine(directory.Path, "stash.db"));

        using var connection = database.Open();

        Scalar(connection, "SELECT COUNT(*) FROM tabs;").Should().Be(1L);
    }

    /// <summary>起動し直しても、作り直さずに中身を残す。</summary>
    [Fact]
    public void Initialize_起動し直しても中身を残す()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "stash.db");
        var database = new StashDatabase(file);
        using (var connection = database.Open())
            Execute(connection, "UPDATE tabs SET name = '案件' WHERE id = 1;");

        var restarted = new StashDatabase(file);
        restarted.Initialize();

        using var reopened = restarted.Open();
        Scalar(reopened, "SELECT name FROM tabs WHERE id = 1;").Should().Be("案件");
        Scalar(reopened, "SELECT COUNT(*) FROM tabs;").Should().Be(1L);
    }

    /// <summary>版 1 のファイルは、起動の記録を残したまま、種類と名前の列を足す。</summary>
    [Fact]
    public void Initialize_版1から起動の記録を残して移す()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "stash.db");
        using (var connection = new StashDatabase(file).Open())
        {
            // 版 2 と版 3 で足したものを外し、版 1 のファイルを作る
            Execute(connection, "ALTER TABLE items DROP COLUMN memo;");
            Execute(connection, "DROP INDEX launch_log_launched_at;");
            Execute(connection, "DROP TABLE tab_id_sequence;");
            Execute(connection, "INSERT INTO tabs (id, name, position) VALUES (5, 'b', 1);");
            Execute(connection, "ALTER TABLE launch_log DROP COLUMN kind;");
            Execute(connection, "ALTER TABLE launch_log DROP COLUMN display_name;");
            Execute(connection, "INSERT INTO launch_log (target, launched_at, succeeded) VALUES ('a', '2026-01-01T00:00:00.0000000+00:00', 1);");
            Execute(connection, "PRAGMA user_version = 1;");
        }

        var restarted = new StashDatabase(file);
        restarted.Initialize();

        using var reopened = restarted.Open();
        Scalar(reopened, "PRAGMA user_version;").Should().Be((long)StashDatabase.SchemaVersion);
        Scalar(reopened, "SELECT target FROM launch_log WHERE kind IS NULL AND display_name IS NULL;").Should().Be("a");
        Scalar(reopened, "SELECT last FROM tab_id_sequence;").Should().Be(5L, "振った最大のタブの ID から数え始める");
    }

    /// <summary>版 2 のファイルは、登録した項目を残したまま、メモの列を空で足す。</summary>
    [Fact]
    public void Initialize_版2から項目を残してメモの列を足す()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "stash.db");
        using (var connection = new StashDatabase(file).Open())
        {
            Execute(connection, "ALTER TABLE items DROP COLUMN memo;");
            Execute(connection, "INSERT INTO items (tab_id, kind, target, display_name, position, created_at) VALUES (1, 0, 'C:\\a.txt', 'a', 0, '2026-01-01T00:00:00.0000000+00:00');");
            Execute(connection, "PRAGMA user_version = 2;");
        }

        var restarted = new StashDatabase(file);
        restarted.Initialize();

        using var reopened = restarted.Open();
        Scalar(reopened, "PRAGMA user_version;").Should().Be((long)StashDatabase.SchemaVersion);
        Scalar(reopened, "SELECT memo FROM items WHERE display_name = 'a';").Should().Be(string.Empty);
    }

    /// <summary>このアプリより新しい版のファイルは、壊さないよう開かない。</summary>
    [Fact]
    public void Initialize_新しい版のファイルは断る()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "stash.db");
        using (var connection = new StashDatabase(file).Open())
            Execute(connection, $"PRAGMA user_version = {StashDatabase.SchemaVersion + 1};");
        var restarted = new StashDatabase(file);

        var act = restarted.Initialize;

        act.Should().Throw<InvalidOperationException>();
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
}
