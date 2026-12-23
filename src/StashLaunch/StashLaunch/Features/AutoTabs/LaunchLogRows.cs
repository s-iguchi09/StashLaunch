using Microsoft.Data.Sqlite;
using StashLaunch.Features.StashBoard;

namespace StashLaunch.Features.AutoTabs;

/// <summary>
/// 起動ログの 1 件。
/// </summary>
/// <param name="Target">起動した対象。</param>
/// <param name="Kind">記録した種類。古い記録なら <see langword="null"/>。</param>
/// <param name="Name">記録した名前。古い記録なら <see langword="null"/>。</param>
/// <param name="LaunchedAt">起動した日時(UTC の ISO 8601)。</param>
internal sealed record LaunchLogRow(string Target, StashItemKind? Kind, string? Name, string LaunchedAt);

/// <summary>
/// 起動ログを読む、ハンドラーどうしで共通の処理。
/// </summary>
internal static class LaunchLogRows
{
    /// <summary>起動ログを残す長さ。これより古い記録は消し、「よく使う」の回数にも数えない。</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    /// <summary>
    /// 開けた起動の記録を、古い順に読む。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="since">これより後の記録だけを読む。</param>
    /// <returns>記録の一覧。</returns>
    public static List<LaunchLogRow> LoadSucceeded(SqliteConnection connection, DateTimeOffset since)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT target, kind, display_name, launched_at FROM launch_log WHERE succeeded = 1 AND launched_at >= $since ORDER BY launched_at, id;";
        command.Parameters.AddWithValue("$since", since.ToString("O"));
        using var reader = command.ExecuteReader();
        var rows = new List<LaunchLogRow>();
        while (reader.Read())
        {
            rows.Add(new(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : (StashItemKind)reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3)));
        }

        return rows;
    }
}
