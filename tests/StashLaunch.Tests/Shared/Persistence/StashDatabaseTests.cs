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
