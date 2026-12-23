using Microsoft.Data.Sqlite;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// 利用者が作るタブ。項目を手で登録して並べる。
/// </summary>
/// <param name="Id">タブの ID。</param>
/// <param name="Name">タブの名前。</param>
/// <param name="Position">タブの並び順(0 から)。</param>
public sealed record StashTab(long Id, string Name, int Position);

/// <summary>
/// タブの行を読み書きする、ハンドラーどうしで共通の処理。
/// </summary>
internal static class TabRows
{
    /// <summary>タブの名前の長さの上限。</summary>
    public const int MaxNameLength = 40;

    /// <summary>
    /// タブを並び順に読む。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。無ければ <see langword="null"/>。</param>
    /// <returns>並び順のタブ。</returns>
    public static List<StashTab> LoadAll(SqliteConnection connection, SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id, name, position FROM tabs ORDER BY position, id;";
        using var reader = command.ExecuteReader();
        var tabs = new List<StashTab>();
        while (reader.Read())
            tabs.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt32(2)));
        return tabs;
    }

    /// <summary>
    /// タブを足す。並び順はあとで <see cref="WriteOrder"/> で整える。
    /// </summary>
    /// <remarks>
    /// ID は、これまでに振った最大の ID の次にする。消したタブの ID を使い回すと、そのタブを戻す操作が新しいタブに及ぶため。
    /// </remarks>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。</param>
    /// <param name="name">名前。</param>
    /// <param name="position">並び順。</param>
    /// <returns>振った ID。</returns>
    public static long Insert(SqliteConnection connection, SqliteTransaction transaction, string name, int position)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            UPDATE tab_id_sequence SET last = MAX(last, (SELECT COALESCE(MAX(id), 0) FROM tabs)) + 1;
            INSERT INTO tabs (id, name, position) VALUES ((SELECT last FROM tab_id_sequence), $name, $position) RETURNING id;
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$position", position);
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>
    /// タブの並び順を、渡した順に 0 から振り直す。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。</param>
    /// <param name="orderedIds">並べたい順のタブの ID。</param>
    public static void WriteOrder(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<long> orderedIds)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE tabs SET position = $position WHERE id = $id;";
        var position = command.Parameters.Add("$position", SqliteType.Integer);
        var id = command.Parameters.Add("$id", SqliteType.Integer);
        for (var i = 0; i < orderedIds.Count; i++)
        {
            position.Value = i;
            id.Value = orderedIds[i];
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// 名前の前後の空白を除き、長すぎれば切り詰める。絵文字などの 2 つで 1 文字の途中では切らない。
    /// </summary>
    /// <param name="name">名前。</param>
    /// <returns>整えた名前。空白だけなら空。</returns>
    public static string Normalize(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length <= MaxNameLength)
            return trimmed;

        var length = char.IsHighSurrogate(trimmed[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength;
        return trimmed[..length];
    }
}
