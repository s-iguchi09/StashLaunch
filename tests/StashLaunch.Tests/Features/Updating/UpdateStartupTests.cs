using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.Settings;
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

        CanApply(Executable).Should().Be(expected);
        File.Exists(_paths.SettingsFile).Should().Be(json is not null);
    }

    /// <summary>1桁目か2桁目が上がった版は、利用者がその版を選んだときだけ入れ替える。飛ばした版などのファイルが残っていても入れ替えない。</summary>
    /// <param name="current">今の版。</param>
    /// <param name="downloaded">ダウンロードしておいた版。</param>
    /// <param name="approved">利用者が選んだ版。</param>
    /// <param name="expected">入れ替えてよいかどうか。</param>
    [Theory]
    [InlineData("1.2.3", "1.2.4", null, true)]
    [InlineData("1.2.3", "1.3.0", null, false)]
    [InlineData("1.2.3", "1.3.0", "1.3.0", true)]
    [InlineData("1.2.3", "2.0.0", "1.3.0", false)]
    [InlineData("1.2.3", null, "1.3.0", false)]
    [InlineData(null, "1.2.4", null, false)]
    public void CanApply_大きな版は選んだときだけ入れ替える(string? current, string? downloaded, string? approved, bool expected)
    {
        File.WriteAllText(_paths.SettingsFile, approved is null ? "{}" : $$"""{ "approvedVersion": "{{approved}}" }""");

        UpdateStartup.CanApply(_paths, Executable, ToVersion(current), ToVersion(downloaded)).Should().Be(expected);
    }

    /// <summary>更新を選んだ後で自動更新を切ったら、選んだことも取り消す。切っている間に選んだことにしようとしても残さず、自動更新を戻しても入れ替えない。</summary>
    [Fact]
    public void CanApply_自動更新を切ったら選んだことも取り消す()
    {
        using var settings = new SettingsStore(_paths, NullLogger<SettingsStore>.Instance);
        settings.Save(new AppSettings { ApprovedVersion = "1.3.0" });
        UpdateStartup.CanApply(_paths, Executable, new Version(1, 2, 3), new Version(1, 3, 0)).Should().BeTrue();

        settings.Update(current => current with { AutoUpdate = false });
        settings.Current.ApprovedVersion.Should().BeNull();
        File.ReadAllText(_paths.SettingsFile).Should().NotContain("1.3.0");
        settings.Update(current => current with { ApprovedVersion = "1.3.0" });
        settings.Current.ApprovedVersion.Should().BeNull();
        File.ReadAllText(_paths.SettingsFile).Should().NotContain("1.3.0");

        settings.Update(current => current with { AutoUpdate = true });

        UpdateStartup.CanApply(_paths, Executable, new Version(1, 2, 3), new Version(1, 3, 0)).Should().BeFalse();
    }

    /// <summary>設定のファイルを手で書き換えて自動更新を切り、設定画面で戻したときも、前に選んだ版には入れ替えない。</summary>
    [Fact]
    public void CanApply_手で自動更新を切っても選んだことを取り消す()
    {
        File.WriteAllText(_paths.SettingsFile, """{ "autoUpdate": false, "approvedVersion": "1.3.0" }""");
        using var settings = new SettingsStore(_paths, NullLogger<SettingsStore>.Instance);

        settings.Update(current => current with { AutoUpdate = true });

        UpdateStartup.CanApply(_paths, Executable, new Version(1, 2, 3), new Version(1, 3, 0)).Should().BeFalse();
    }

    /// <summary>手で自動更新を切って起動し、何も保存せずに終えてから手で戻したときも、前に選んだ版には入れ替えない。</summary>
    [Fact]
    public void CanApply_切って起動したら手で戻しても入れ替えない()
    {
        File.WriteAllText(_paths.SettingsFile, """{ "autoUpdate": false, "columns": 7, "approvedVersion": "1.3.0" }""");
        using (var settings = new SettingsStore(_paths, NullLogger<SettingsStore>.Instance))
        {
            settings.Load().Should().BeTrue();
            settings.Current.Columns.Should().Be(7);
        }

        File.WriteAllText(_paths.SettingsFile, File.ReadAllText(_paths.SettingsFile).Replace("\"autoUpdate\": false", "\"autoUpdate\": true"));

        SettingsStore.ReadBeforeStart(_paths)!.AutoUpdate.Should().BeTrue();
        UpdateStartup.CanApply(_paths, Executable, new Version(1, 2, 3), new Version(1, 3, 0)).Should().BeFalse();
    }

    /// <summary>自動更新を切ろうとして書き間違えたファイルに、ほかの設定を保存しても、前に選んだ版には入れ替えない。</summary>
    [Fact]
    public void CanApply_読めないファイルに保存したら選んだことを取り消す()
    {
        using var settings = new SettingsStore(_paths, NullLogger<SettingsStore>.Instance);
        settings.Save(new AppSettings { ApprovedVersion = "1.3.0" });
        File.WriteAllText(_paths.SettingsFile, """{ "autoUpdate": flase, "approvedVersion": "1.3.0" }""");

        settings.Update(current => current with { Columns = 7 });

        SettingsStore.ReadBeforeStart(_paths)!.Columns.Should().Be(7);
        UpdateStartup.CanApply(_paths, Executable, new Version(1, 2, 3), new Version(1, 3, 0)).Should().BeFalse();
    }

    /// <summary>
    /// 版の文字を読む。
    /// </summary>
    /// <param name="text">版の文字。なければ <see langword="null"/>。</param>
    /// <returns>版。</returns>
    private static Version? ToVersion(string? text) => text is null ? null : Version.Parse(text);

    /// <summary>
    /// 修正だけの版をダウンロードしてあるときに、入れ替えてよいかを調べる。
    /// </summary>
    /// <param name="executable">今動いている実行ファイル。</param>
    /// <returns>入れ替えてよければ <see langword="true"/>。</returns>
    private bool CanApply(string executable) => UpdateStartup.CanApply(_paths, executable, new Version(1, 2, 3), new Version(1, 2, 4));

    /// <summary>常駐している間は入れ替えず、終わったら入れ替える。</summary>
    [Fact]
    public void CanApply_常駐していれば入れ替えない()
    {
        using (SingleInstanceGuard.TryAcquire(_paths))
            CanApply(Executable).Should().BeFalse();

        CanApply(Executable).Should().BeTrue();
    }

    /// <summary>データの置き場所が違っても、同じ実行ファイルのプロセスがある間は入れ替えない。自分と、別のフォルダのものは数えない。</summary>
    [Fact]
    public void CanApply_同じ実行ファイルのプロセスがあれば入れ替えない()
    {
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Executable);

        // 標準入力を閉じるまで待ち続ける。/d で、この PC の自動実行の設定を使わない
        using var process = Process.Start(new ProcessStartInfo(Executable, "/d") { RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true })!;
        try
        {
            process.StandardOutput.ReadLine();
            CanApply(Executable).Should().BeFalse();
            SingleInstanceGuard.HasOtherProcess(Executable, process.Id).Should().BeFalse();
            CanApply(Path.Combine(_directory.FullName, "other", Path.GetFileName(Executable))).Should().BeTrue();
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }

        CanApply(Executable).Should().BeTrue();
    }

    /// <summary>自分のプロセスの場所を読める。</summary>
    [Fact]
    public void GetProcessPath_自分の実行ファイルの場所を返す() =>
        Kernel32.GetProcessPath(Environment.ProcessId).Should().BeEquivalentTo(Environment.ProcessPath);

    /// <summary>データベースがまだなければ、控えを取らず、フォルダも作らない。</summary>
    [Fact]
    public void Create_データベースがなければ何もしない()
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

    /// <summary>控えは新しい3つを残し、利用者が置いたほかのファイルは消さない。</summary>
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

    /// <summary>データベースが壊れていて控えを取れないときは、前の控えを消さず、壊れた控えも残さない。</summary>
    [Fact]
    public void Create_取れなければ前の控えを残す()
    {
        Directory.CreateDirectory(_paths.BackupDirectory);
        var previous = Path.Combine(_paths.BackupDirectory, "stash-20260101-000000-000.db");
        File.WriteAllText(previous, "前の控え");
        File.WriteAllText(_paths.DatabaseFile, new string('x', 10_000));

        var create = () => new DatabaseBackup(_paths, TimeProvider.System).Create();

        create.Should().Throw<SqliteException>();
        Directory.GetFiles(_paths.BackupDirectory, "stash-*.db").Should().Equal(previous);
        File.ReadAllText(previous).Should().Be("前の控え");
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
