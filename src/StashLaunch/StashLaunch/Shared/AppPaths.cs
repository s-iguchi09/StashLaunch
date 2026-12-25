using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace StashLaunch.Shared;

/// <summary>
/// 設定やログなど、アプリが読み書きするデータの置き場所。
/// </summary>
public sealed class AppPaths
{
    /// <summary>データの置き場所を差し替える環境変数の名前。動作確認で、利用者のデータと分けるために使う。</summary>
    public const string DataDirectoryVariable = "STASHLAUNCH_DATA_DIR";

    /// <summary>
    /// 置き場所を指定して初期化する。
    /// </summary>
    /// <param name="dataDirectory">データを置くフォルダ。<see langword="null"/> か空なら既定の場所(%AppData%\StashLaunch)を使う。</param>
    public AppPaths(string? dataDirectory)
    {
        var defaultDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StashLaunch");
        DataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
            ? defaultDirectory
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));

        // 既定の場所を環境変数で指定したときも、指定しないときと同じアプリとして扱う
        if (string.Equals(DataDirectory, defaultDirectory, StringComparison.OrdinalIgnoreCase))
        {
            InstanceName = "StashLaunch";
            return;
        }

        // 置き場所ごとに別のアプリとして扱い、常駐中の本体と動作確認用の本体がぶつからないようにする
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(DataDirectory.ToUpperInvariant()));
        InstanceName = $"StashLaunch-{Convert.ToHexString(hash, 0, 8)}";
    }

    /// <summary>データを置くフォルダの絶対パス。</summary>
    public string DataDirectory { get; }

    /// <summary>設定ファイルの絶対パス。</summary>
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    /// <summary>ログを置くフォルダの絶対パス。</summary>
    public string LogDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>Stash の内容を保存するデータベースの絶対パス。</summary>
    public string DatabaseFile => Path.Combine(DataDirectory, "stash.db");

    /// <summary>アイコンのキャッシュを置くフォルダの絶対パス。</summary>
    public string IconCacheDirectory => Path.Combine(DataDirectory, "icons");

    /// <summary>データベースの控えを置くフォルダの絶対パス。</summary>
    public string BackupDirectory => Path.Combine(DataDirectory, "backups");

    /// <summary>多重起動の判定に使う名前。データの置き場所ごとに異なる。</summary>
    public string InstanceName { get; }

    /// <summary>
    /// 環境変数を見て置き場所を決める。
    /// </summary>
    /// <returns>決まった置き場所。</returns>
    public static AppPaths FromEnvironment() =>
        new(Environment.GetEnvironmentVariable(DataDirectoryVariable));

    /// <summary>
    /// 環境変数の置き場所を、今の作業フォルダから見た絶対パスに書き換える。
    /// 更新のときに別の作業フォルダで起動されるプロセスも、同じ置き場所を使うようにする。
    /// </summary>
    public static void FixEnvironment()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataDirectoryVariable)))
            Environment.SetEnvironmentVariable(DataDirectoryVariable, FromEnvironment().DataDirectory);
    }
}
