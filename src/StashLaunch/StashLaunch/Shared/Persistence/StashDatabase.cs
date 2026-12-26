using Microsoft.Data.Sqlite;
using System.IO;

namespace StashLaunch.Shared.Persistence;

/// <summary>
/// Stash の内容を保存する SQLite のデータベース。接続を開き、スキーマを最新の版にそろえる。
/// </summary>
public sealed class StashDatabase
{
    /// <summary>このアプリが扱えるスキーマの版。<c>PRAGMA user_version</c> に記録する。</summary>
    public const int SchemaVersion = 3;

    /// <summary>ほかの接続が書き込み中のときに待つ長さ(秒)。</summary>
    private const int BusyTimeoutSeconds = 3;

    /// <summary>最初から用意しておく「Stash」タブの ID。</summary>
    public const long DefaultTabId = 1;

    /// <summary>
    /// 版ごとに、ひとつ前の版から上げる SQL。添字 0 が版 1 への変更。
    /// 項目の ID は外した後も使い回さない(AUTOINCREMENT)。待たされた解除や移動が、後から登録した別の項目に当たらないようにする。
    /// </summary>
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE tabs (
            id INTEGER PRIMARY KEY,
            name TEXT NOT NULL,
            position INTEGER NOT NULL
        );
        CREATE TABLE items (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            tab_id INTEGER NOT NULL REFERENCES tabs(id) ON DELETE CASCADE,
            kind INTEGER NOT NULL,
            target TEXT NOT NULL,
            display_name TEXT NOT NULL,
            position INTEGER NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE INDEX items_tab_position ON items(tab_id, position);
        CREATE TABLE launch_log (
            id INTEGER PRIMARY KEY,
            item_id INTEGER,
            target TEXT NOT NULL,
            launched_at TEXT NOT NULL,
            succeeded INTEGER NOT NULL
        );
        CREATE INDEX launch_log_target ON launch_log(target);
        INSERT INTO tabs (id, name, position) VALUES (1, 'Stash', 0);
        """,
        // 版 2: 「よく使う」「履歴」タブで、登録していない対象も種類と名前で出せるよう、起動ログに記録する。古い記録は空のまま。
        // タブの ID は、消したタブの ID を使い回さないよう、振った最大の ID を覚えておく(元に戻すときに別のタブへ戻さないため)
        """
        ALTER TABLE launch_log ADD COLUMN kind INTEGER;
        ALTER TABLE launch_log ADD COLUMN display_name TEXT;
        CREATE INDEX launch_log_launched_at ON launch_log(launched_at);
        CREATE TABLE tab_id_sequence (last INTEGER NOT NULL);
        INSERT INTO tab_id_sequence (last) SELECT COALESCE(MAX(id), 0) FROM tabs;
        """,
        // 版 3: 縦型のリストで、名前の下に出すメモ。書いていない項目は空のまま
        """
        ALTER TABLE items ADD COLUMN memo TEXT NOT NULL DEFAULT '';
        """,
    ];

    /// <summary>接続に使う文字列。</summary>
    private readonly string _connectionString;

    /// <summary>スキーマをそろえる処理を、同時に 1 つだけ走らせるための鍵。</summary>
    private readonly Lock _initializeGate = new();

    /// <summary>スキーマを最新の版にそろえ終えたかどうか。</summary>
    private volatile bool _initialized;

    /// <summary>
    /// データベースのファイルを指定して初期化する。ファイルはまだ開かない。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    public StashDatabase(AppPaths paths)
        : this(paths.DatabaseFile)
    {
    }

    /// <summary>
    /// データベースのファイルを指定して初期化する。ファイルはまだ開かない。
    /// </summary>
    /// <param name="file">データベースのファイルの絶対パス。</param>
    public StashDatabase(string file)
    {
        File = file;

        // 使い終わった接続はすぐ閉じる。開く処理は 1ms 未満で、ファイルを握り続けない方が扱いやすい
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,

            // 省くと、busy_timeout とは別に 30 秒までやり直し、その間は変更の待ち行列が止まる
            DefaultTimeout = BusyTimeoutSeconds,
        }.ToString();
    }

    /// <summary>データベースのファイルの絶対パス。</summary>
    public string File { get; }

    /// <summary>
    /// ファイルが無ければ作り、スキーマを最新の版に上げる。WAL にもここで切り替える。
    /// 済んでいれば何もしない。<see cref="Open"/> も最初に呼ぶので、先に呼んでおくと最初の操作が待たされない。
    /// </summary>
    /// <exception cref="InvalidOperationException">このアプリより新しい版のスキーマだったとき。</exception>
    public void Initialize()
    {
        if (_initialized)
            return;

        lock (_initializeGate)
        {
            if (_initialized)
                return;

            using var connection = Connect();
            Migrate(connection);
            _initialized = true;
        }
    }

    /// <summary>
    /// 接続を開く。初めてなら、先にスキーマを最新の版にそろえる。外部キーの制約を有効にし、ほかの接続が書き込み中なら少し待つ。
    /// </summary>
    /// <returns>開いた接続。</returns>
    /// <exception cref="InvalidOperationException">このアプリより新しい版のスキーマだったとき。</exception>
    public SqliteConnection Open()
    {
        Initialize();
        return Connect();
    }

    /// <summary>
    /// スキーマを最新の版に上げる。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <exception cref="InvalidOperationException">このアプリより新しい版のスキーマだったとき。</exception>
    private static void Migrate(SqliteConnection connection)
    {
        // WAL はファイルに記録されるので、一度切り替えれば次からの接続にも効く
        Execute(connection, "PRAGMA journal_mode = WAL;");

        var version = Convert.ToInt32(Scalar(connection, "PRAGMA user_version;"));
        if (version > SchemaVersion)
            throw new InvalidOperationException($"データベースの版 {version} は、このアプリが扱える版 {SchemaVersion} より新しいため開けません。");

        for (var next = version + 1; next <= SchemaVersion; next++)
        {
            // 版を上げる途中で失敗したら、上げる前の状態に戻す
            using var transaction = connection.BeginTransaction();
            Execute(connection, Migrations[next - 1], transaction);
            Execute(connection, $"PRAGMA user_version = {next};", transaction);
            transaction.Commit();
        }
    }

    /// <summary>
    /// 接続を開く。フォルダが無ければ作る。外部キーの制約を有効にし、ほかの接続が書き込み中なら少し待つ。
    /// </summary>
    /// <returns>開いた接続。使い終わったら破棄する。</returns>
    private SqliteConnection Connect()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            Execute(connection, $"PRAGMA foreign_keys = ON; PRAGMA busy_timeout = {BusyTimeoutSeconds * 1000};");
            return connection;
        }
        catch
        {
            // Pooling を切っているので、失敗した接続はここで閉じないとファイルを握ったままになる
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 結果を返さない SQL を実行する。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="sql">SQL。</param>
    /// <param name="transaction">トランザクション。無ければ <see langword="null"/>。</param>
    private static void Execute(SqliteConnection connection, string sql, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// 値を 1 つ返す SQL を実行する。
    /// </summary>
    /// <param name="connection">接続。</param>
    /// <param name="sql">SQL。</param>
    /// <returns>最初の行の最初の列の値。</returns>
    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
