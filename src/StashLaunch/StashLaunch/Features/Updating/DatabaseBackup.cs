using Microsoft.Data.Sqlite;
using StashLaunch.Shared;
using System.Globalization;
using System.IO;

namespace StashLaunch.Features.Updating;

/// <summary>
/// データベースの控えを取る。新しいものから決まった数だけを残す。
/// </summary>
/// <param name="paths">データの置き場所。</param>
/// <param name="time">時刻の元。</param>
public sealed class DatabaseBackup(AppPaths paths, TimeProvider time)
{
    /// <summary>残す控えの数。</summary>
    internal const int KeepCount = 3;

    /// <summary>控えのファイル名の始まり。</summary>
    private const string Prefix = "stash-";

    /// <summary>書きかけの控えのファイル名。</summary>
    internal const string TemporaryName = "stash.db.tmp";

    /// <summary>控えのファイル名に入れる時刻の形式。名前の順が時刻の順になる。</summary>
    private const string TimeFormat = "yyyyMMdd-HHmmss-fff";

    /// <summary>
    /// 控えを取る。
    /// </summary>
    /// <returns>控えのファイル。データベースがまだ無ければ <see langword="null"/>。</returns>
    public string? Create()
    {
        if (!File.Exists(paths.DatabaseFile))
            return null;

        Directory.CreateDirectory(paths.BackupDirectory);
        var file = Path.Combine(
            paths.BackupDirectory,
            Prefix + time.GetUtcNow().ToString(TimeFormat, CultureInfo.InvariantCulture) + ".db");

        // 途中で止まったものを控えと取り違えないよう、別の名前で書き終えてから名前を変える。
        // 失敗してもたまらないよう、いつも同じ名前を使い、前に残ったものは消してから書く
        var temporary = Path.Combine(paths.BackupDirectory, TemporaryName);
        File.Delete(temporary);
        Copy(temporary);
        File.Move(temporary, file);
        RemoveOld(file);
        return file;
    }

    /// <summary>
    /// データベースの中身を写す。まだ本体のファイルに移っていない書き込み(WAL)も含める。
    /// </summary>
    /// <param name="destination">写す先のファイル。</param>
    private void Copy(string destination)
    {
        using var source = Open(paths.DatabaseFile, SqliteOpenMode.ReadWrite);
        using var target = Open(destination, SqliteOpenMode.ReadWriteCreate);
        source.BackupDatabase(target);
    }

    /// <summary>
    /// データベースを開く。閉じた後すぐに名前を変えられるよう、接続を使い回さない。
    /// </summary>
    /// <param name="file">ファイル。</param>
    /// <param name="mode">開き方。</param>
    /// <returns>開いた接続。</returns>
    private static SqliteConnection Open(string file, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>
    /// 古い控えを消す。自分で付けた名前のものだけを数え、利用者が置いたほかのファイルには触れない。
    /// </summary>
    /// <param name="latest">今取った控え。PC の時計が戻っていて、名前の順では古く見えても残す。</param>
    private void RemoveOld(string latest)
    {
        var old = Directory.EnumerateFiles(paths.BackupDirectory, Prefix + "*.db")
            .Where(file => IsBackup(file) && !string.Equals(file, latest, StringComparison.OrdinalIgnoreCase))
            .OrderDescending(StringComparer.Ordinal)
            .Skip(KeepCount - 1);
        foreach (var file in old)
            File.Delete(file);
    }

    /// <summary>
    /// 自分で付けた名前の控えかを調べる。
    /// </summary>
    /// <param name="file">ファイル。</param>
    /// <returns>控えなら <see langword="true"/>。</returns>
    private static bool IsBackup(string file) =>
        DateTime.TryParseExact(
            Path.GetFileNameWithoutExtension(file)[Prefix.Length..],
            TimeFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out _);
}
