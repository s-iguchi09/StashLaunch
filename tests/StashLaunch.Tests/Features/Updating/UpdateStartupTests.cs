using Microsoft.Data.Sqlite;
using StashLaunch.Features.Updating;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using StashLaunch.Shell;
using System.Diagnostics;
using System.IO;

namespace StashLaunch.Tests.Features.Updating;

/// <summary>
/// 常駐を始める前の更新の処理(<see cref="UpdateStartup"/> と <see cref="DatabaseBackup"/>)のテスト。
/// </summary>
public sealed class UpdateStartupTests : IDisposable
{
    /// <summary>データを置くフォルダ。</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("StashLaunchTests");

    /// <summary>データの置き場所。</summary>
    private readonly AppPaths _paths;

    /// <summary>本体の実行ファイルに見立てたパス。</summary>
    private string Executable => Path.Combine(_directory.FullName, "StashLaunchTestProbe.exe");

    /// <summary>
    /// 空のフォルダで始める。
    /// </summary>
    public UpdateStartupTests() => _paths = new AppPaths(_directory.FullName);

    /// <summary>設定で切っているときと、設定を読めないときは入れ替えない。書かれていなければ入れ替える。</summary>
    /// <param name="json">設定の中身。<see langword="null"/> ならファイルを作らない。</param>
    /// <param name="expected">入れ替えてよいかどうか。</param>
    [Theory]
    [InlineData(null, true)]
    [InlineData("{}", true)]
    [InlineData("{ \"autoUpdate\": false }", false)]
    [InlineData("{ 壊れた設定", false)]
    public void CanApply_設定に従う(string? json, bool expected)
    {
        if (json is not null)
            File.WriteAllText(_paths.SettingsFile, json);

        UpdateStartup.CanApply(_paths, Executable).Should().Be(expected);
        File.Exists(_paths.SettingsFile).Should().Be(json is not null);
    }

    /// <summary>常駐している間は入れ替えず、終わったら入れ替える。</summary>
    [Fact]
    public void CanApply_常駐していれば入れ替えない()
    {
        using (SingleInstanceGuard.TryAcquire(_paths))
            UpdateStartup.CanApply(_paths, Executable).Should().BeFalse();

        UpdateStartup.CanApply(_paths, Executable).Should().BeTrue();
    }

    /// <summary>データの置き場所が違っても、同じ実行ファイルのプロセスがある間は入れ替えない。別のフォルダのものは数えない。</summary>
    [Fact]
    public void CanApply_同じ実行ファイルのプロセスがあれば入れ替えない()
    {
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Executable);

        // 標準入力を閉じるまで待ち続ける。/d で、この PC の自動実行の設定を使わない
        using var process = Process.Start(new ProcessStartInfo(Executable, "/d") { RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true })!;
        try
        {
            process.StandardOutput.ReadLine();
            UpdateStartup.CanApply(_paths, Executable).Should().BeFalse();
            UpdateStartup.CanApply(_paths, Path.Combine(_directory.FullName, "other", Path.GetFileName(Executable))).Should().BeTrue();
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }

        UpdateStartup.CanApply(_paths, Executable).Should().BeTrue();
    }

    /// <summary>自分のプロセスは数えない。</summary>
    [Fact]
    public void HasOtherProcess_自分は数えない()
    {
        var executable = Kernel32.GetProcessPath(Environment.ProcessId);

        executable.Should().BeEquivalentTo(Environment.ProcessPath);
        SingleInstanceGuard.HasOtherProcess(Path.Combine(_directory.FullName, Path.GetFileName(executable!))).Should().BeFalse();
    }

    /// <summary>データベースがまだ無ければ、控えを取らず、フォルダも作らない。</summary>
    [Fact]
    public void Create_データベースが無ければ何もしない()
    {
        new DatabaseBackup(_paths, TimeProvider.System).Create().Should().BeNull();

        Directory.Exists(_paths.BackupDirectory).Should().BeFalse();
    }

    /// <summary>使っている途中で、まだ本体のファイルに移っていない書き込みも控えに入る。</summary>
    [Fact]
    public void Create_WALの書き込みも控える()
    {
        using var connection = OpenDatabase(_paths.DatabaseFile);
        Execute(connection, "PRAGMA journal_mode = WAL; PRAGMA wal_autocheckpoint = 0; CREATE TABLE t (v TEXT); INSERT INTO t VALUES ('中身');");

        var file = new DatabaseBackup(_paths, TimeProvider.System).Create();

        using var backup = OpenDatabase(file!);
        using var command = backup.CreateCommand();
        command.CommandText = "SELECT v FROM t;";
        command.ExecuteScalar().Should().Be("中身");
    }

    /// <summary>前に途中で止まった書きかけがあっても控えを取れ、書きかけは残らない。</summary>
    [Fact]
    public void Create_前の書きかけを片付ける()
    {
        using (var connection = OpenDatabase(_paths.DatabaseFile))
            Execute(connection, "CREATE TABLE t (v TEXT);");
        Directory.CreateDirectory(_paths.BackupDirectory);
        File.WriteAllText(Path.Combine(_paths.BackupDirectory, DatabaseBackup.TemporaryName), "壊れた書きかけ");

        var file = new DatabaseBackup(_paths, TimeProvider.System).Create();

        Directory.GetFiles(_paths.BackupDirectory).Should().Equal(file);
    }

    /// <summary>控えは新しい 3 つを残し、利用者が置いたほかのファイルは消さない。</summary>
    [Fact]
    public void Create_古い控えだけを消す()
    {
        using (var connection = OpenDatabase(_paths.DatabaseFile))
            Execute(connection, "CREATE TABLE t (v TEXT);");
        Directory.CreateDirectory(_paths.BackupDirectory);
        var mine = Path.Combine(_paths.BackupDirectory, "stash-自分の控え.db");
        File.WriteAllText(mine, string.Empty);

        var files = Enumerable.Range(0, 5)
            .Select(day => new DatabaseBackup(_paths, new FixedTime(new(2026, 1, 1 + day, 0, 0, 0, TimeSpan.Zero))).Create()!)
            .ToList();

        Directory.GetFiles(_paths.BackupDirectory).Should().BeEquivalentTo([.. files.Skip(2), mine]);
    }

    /// <summary>PC の時計が戻っていても、今取った控えは消さない。</summary>
    [Fact]
    public void Create_時計が戻っていても今の控えを残す()
    {
        using (var connection = OpenDatabase(_paths.DatabaseFile))
            Execute(connection, "CREATE TABLE t (v TEXT);");
        foreach (var day in Enumerable.Range(10, 3))
            new DatabaseBackup(_paths, new FixedTime(new(2026, 1, day, 0, 0, 0, TimeSpan.Zero))).Create();

        var file = new DatabaseBackup(_paths, new FixedTime(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))).Create();

        Directory.GetFiles(_paths.BackupDirectory).Should().HaveCount(DatabaseBackup.KeepCount).And.Contain(file);
    }

    /// <summary>
    /// データベースを開く。
    /// </summary>
    /// <param name="file">ファイル。</param>
    /// <returns>開いた接続。</returns>
    private static SqliteConnection OpenDatabase(string file)
    {
        var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        return connection;
    }

    /// <summary>
    /// SQL を実行する。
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
    /// データのフォルダを消す。
    /// </summary>
    public void Dispose() => _directory.Delete(recursive: true);

    /// <summary>
    /// 決めた時刻を返す時計。
    /// </summary>
    /// <param name="now">返す時刻。</param>
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        /// <summary>
        /// 決めた時刻を返す。
        /// </summary>
        /// <returns>時刻。</returns>
        public override DateTimeOffset GetUtcNow() => now;
    }
}
