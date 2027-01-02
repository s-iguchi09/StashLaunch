using Microsoft.Data.Sqlite;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// Stash の項目の行を読み書きする、ハンドラーどうしで共通の処理。
/// </summary>
internal static class StashItemRows
{
    /// <summary>項目を読むときの列。<see cref="Read"/> の順と合わせる。</summary>
    private const string Columns = "id, tab_id, kind, target, display_name, position, memo";

    /// <summary>
    /// タブの項目を並び順に読む。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。なければ <see langword="null"/>。</param>
    /// <param name="tabId">タブの ID。</param>
    /// <returns>並び順の項目。</returns>
    public static List<StashItem> LoadTab(SqliteConnection connection, SqliteTransaction? transaction, long tabId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM items WHERE tab_id = $tab ORDER BY position, id;";
        command.Parameters.AddWithValue("$tab", tabId);
        using var reader = command.ExecuteReader();
        var items = new List<StashItem>();
        while (reader.Read())
            items.Add(Read(reader));
        return items;
    }

    /// <summary>
    /// 項目を ID で読む。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。</param>
    /// <param name="id">項目の ID。</param>
    /// <returns>項目。なければ <see langword="null"/>。</returns>
    public static StashItem? Find(SqliteConnection connection, SqliteTransaction? transaction, long id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM items WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    /// <summary>
    /// 項目を登録する。並び順はあとで <see cref="WriteOrder"/> で整える。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。</param>
    /// <param name="item">登録する項目。<see cref="StashItem.Id"/> が 0 なら新しい ID を振る。</param>
    /// <param name="createdAt">登録した日時。</param>
    /// <returns>振った ID。</returns>
    public static long Insert(SqliteConnection connection, SqliteTransaction transaction, StashItem item, DateTimeOffset createdAt)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO items (id, tab_id, kind, target, display_name, position, memo, created_at)
            VALUES ($id, $tab, $kind, $target, $name, $position, $memo, $created)
            RETURNING id;
            """;
        command.Parameters.AddWithValue("$id", item.Id == 0 ? DBNull.Value : item.Id);
        command.Parameters.AddWithValue("$tab", item.TabId);
        command.Parameters.AddWithValue("$kind", (int)item.Kind);
        command.Parameters.AddWithValue("$target", item.Target);
        command.Parameters.AddWithValue("$name", item.DisplayName);
        command.Parameters.AddWithValue("$position", item.Position);
        command.Parameters.AddWithValue("$memo", item.Memo);
        command.Parameters.AddWithValue("$created", createdAt.ToString("O"));
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>
    /// 同じ対象の項目が先にあって、その項目を残すときに、こちらのメモを引き継ぐ。
    /// 残す項目にメモがないときだけ書く。メモがあれば、利用者が後から書いたものとして残す。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。</param>
    /// <param name="existing">残す項目。</param>
    /// <param name="memo">引き継ぐメモ。</param>
    public static void KeepMemo(SqliteConnection connection, SqliteTransaction transaction, StashItem existing, string memo)
    {
        if (existing.Memo.Length > 0 || memo.Length == 0)
            return;

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE items SET memo = $memo WHERE id = $id;";
        command.Parameters.AddWithValue("$memo", memo);
        command.Parameters.AddWithValue("$id", existing.Id);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// 項目の並び順を、渡した順に 0 から振り直す。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="transaction">トランザクション。</param>
    /// <param name="orderedIds">並べたい順の項目の ID。</param>
    public static void WriteOrder(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<long> orderedIds)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE items SET position = $position WHERE id = $id;";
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
    /// 読んだ行を項目にする。
    /// </summary>
    /// <param name="reader">行を指している読み取り。</param>
    /// <returns>項目。</returns>
    private static StashItem Read(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetInt64(1),
        (StashItemKind)reader.GetInt32(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.GetInt32(5),
        reader.GetString(6));
}
