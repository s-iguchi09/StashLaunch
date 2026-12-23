using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定を settings.json から読み込み、保存する。
/// </summary>
/// <param name="paths">データの置き場所。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class SettingsStore(AppPaths paths, ILogger<SettingsStore> logger) : IDisposable
{
    /// <summary>JSON の読み書きの方法。手で編集しやすいよう、コメントと末尾のカンマを許す。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new LenientEnumConverterFactory() },
    };

    /// <summary>保存して設定が変わったことを知らせる流れ。</summary>
    private readonly Subject<AppSettings> _changed = new();

    /// <summary>
    /// 最後の読み込みで、ファイルがあるのに読めなかったかどうか。保存で上書きする前に、原本を控えるのに使う。
    /// </summary>
    private bool _loadFailed;

    /// <summary>現在の設定。<see cref="Load"/> を呼ぶまでは既定値。</summary>
    public AppSettings Current { get; private set; } = new();

    /// <summary>保存して設定が変わったときに、新しい設定を流す。保存した呼び出し元のスレッドで流れる。</summary>
    public Observable<AppSettings> Changed => _changed;

    /// <summary>
    /// 設定を読み込む。ファイルが無ければ、編集の元になるよう既定値で作る。
    /// 壊れていて読めないときは既定値を使い、利用者が直せるようファイルはそのまま残す。
    /// </summary>
    /// <returns>読み込めた、または新しく作るときは <see langword="true"/>。壊れていて既定値にしたときは <see langword="false"/>。</returns>
    public bool Load()
    {
        Current = new();
        _loadFailed = false;
        try
        {
            if (!File.Exists(paths.SettingsFile))
            {
                CreateDefaultFile();
                return true;
            }

            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.SettingsFile), JsonOptions)
                ?? throw new JsonException("設定の中身が null です。");

            // null と書かれた項目は、書かれていない項目と同じく既定値にする
            Current = loaded with { ShowHotkey = loaded.ShowHotkey ?? AppSettings.DefaultShowHotkey };
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "設定を読み込めないため、既定値で起動します。ファイル: {Path}", paths.SettingsFile);
            _loadFailed = true;
            return false;
        }
    }

    /// <summary>
    /// 設定を保存し、変わったことを知らせる。書きかけのファイルが残らないよう、別のファイルに書いてから置き換える。
    /// 起動時に読み込めなかったファイルは、初めて上書きする前に別の名前で残す。
    /// </summary>
    /// <param name="settings">新しい設定。</param>
    /// <exception cref="IOException">書き込めなかったとき。</exception>
    /// <exception cref="UnauthorizedAccessException">書き込む権限が無いとき。</exception>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(paths.DataDirectory);
        BackUpUnreadableFile();
        var temporary = paths.SettingsFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporary, paths.SettingsFile, overwrite: true);

        var changed = settings != Current;
        Current = settings;
        if (changed)
            _changed.OnNext(settings);
    }

    /// <summary>
    /// 知らせる流れを閉じる。
    /// </summary>
    public void Dispose() => _changed.Dispose();

    /// <summary>
    /// 読み込めなかったファイルを、初めて上書きする前に別の名前で残す。利用者が後から中身を直して戻せるようにする。
    /// </summary>
    private void BackUpUnreadableFile()
    {
        if (!_loadFailed || !File.Exists(paths.SettingsFile))
            return;

        var backup = $"{paths.SettingsFile}.broken-{DateTime.Now:yyyyMMdd-HHmmss}";
        File.Copy(paths.SettingsFile, backup, overwrite: true);
        _loadFailed = false;
        logger.LogWarning("読み込めなかった設定のファイルを、上書きする前に残しました。ファイル: {Path}", backup);
    }

    /// <summary>
    /// 既定値の設定ファイルを作る。作れなくても既定値で動くため、ログに残すだけにする。
    /// </summary>
    private void CreateDefaultFile()
    {
        try
        {
            Directory.CreateDirectory(paths.DataDirectory);
            File.WriteAllText(paths.SettingsFile, JsonSerializer.Serialize(Current, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "設定ファイルを作れませんでした。ファイル: {Path}", paths.SettingsFile);
        }
    }
}
