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

    /// <summary>ファイルの読み直しと保存を、同時に 1 つだけ行うための鍵。</summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 現在の設定。<see cref="Load"/> を呼ぶまでは既定値。
    /// 自動の更新だけは、利用者が切っているかもしれないので、読み終えるまで切っておく。
    /// </summary>
    public AppSettings Current { get; private set; } = new() { AutoUpdate = false };

    /// <summary>保存して設定が変わったときに、新しい設定を流す。保存した呼び出し元のスレッドで流れる。</summary>
    public Observable<AppSettings> Changed => _changed;

    /// <summary>
    /// 設定を読み込む。ファイルが無ければ、編集の元になるよう既定値で作る。
    /// 壊れていて読めないときは既定値を使い、利用者が直せるようファイルはそのまま残す。
    /// 自動の更新だけは、利用者が切っていたかもしれないので、選び直すまで切っておく。
    /// </summary>
    /// <returns>読み込めた、または新しく作るときは <see langword="true"/>。壊れていて既定値にしたときは <see langword="false"/>。</returns>
    public bool Load()
    {
        _loadFailed = false;
        try
        {
            var loaded = Read(paths);
            Current = DropApprovalIfOff(loaded);
            if (loaded.ApprovedVersion != Current.ApprovedVersion)
                SaveDroppedApproval();
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // File.Exists は読む権限が無いときも false を返すので、読んでみて、無いとはっきりわかったときだけ作る
            Current = new();
            CreateDefaultFile();
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "設定を読み込めないため、初期設定で起動します。ファイル: {Path}", paths.SettingsFile);
            Current = new() { AutoUpdate = false };
            _loadFailed = true;
            return false;
        }
    }

    /// <summary>
    /// 常駐を始める前に、新しい版へ入れ替えてよいかを決めるために設定を読む。ファイルは作らない。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>設定。ファイルが無ければ既定値。読めず、利用者の選んだ値がわからないときは <see langword="null"/>。</returns>
    public static AppSettings? ReadBeforeStart(AppPaths paths)
    {
        try
        {
            return Read(paths);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // File.Exists は読む権限が無いときも false を返すので、読んでみて、無いとはっきりわかったときだけ既定値にする
            return new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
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
        lock (_gate)
            Write(settings);
    }

    /// <summary>
    /// ファイルを読み直してから一部を変えて保存し、変わったことを知らせる。
    /// 常駐している間に利用者が手で書き換えた項目を、設定の窓の保存で古い値に戻さないようにする。
    /// 読み直せないときは、今の設定を元にし、上書きする前にファイルを別の名前で残す。
    /// </summary>
    /// <param name="change">設定の変え方。</param>
    /// <exception cref="IOException">書き込めなかったとき。</exception>
    /// <exception cref="UnauthorizedAccessException">書き込む権限が無いとき。</exception>
    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (_gate)
            Write(change(ReadLatest()));
    }

    /// <summary>
    /// 保存できなかった設定を、ファイルは変えずに今の設定にする。知らせは流さない。
    /// 次に保存するときに、ファイルに残っている値との違いを変更として知らせるために使う。
    /// </summary>
    /// <param name="settings">今の設定にする値。</param>
    public void SetCurrentUnsaved(AppSettings settings)
    {
        lock (_gate)
            Current = settings;
    }

    /// <summary>
    /// 設定をファイルに書き、変わったことを知らせる。鍵を持った状態で呼ぶ。
    /// </summary>
    /// <param name="settings">新しい設定。</param>
    private void Write(AppSettings settings)
    {
        settings = DropApprovalIfOff(settings);
        Directory.CreateDirectory(paths.DataDirectory);
        BackUpUnreadableFile();
        var temporary = paths.SettingsFile + ".tmp";
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(temporary, json);
        File.Move(temporary, paths.SettingsFile, overwrite: true);

        // 一覧の項目は参照で比べられてしまうので、書いた中身で比べる
        var changed = json != JsonSerializer.Serialize(Current, JsonOptions);
        Current = settings;
        if (changed)
            _changed.OnNext(settings);
    }

    /// <summary>
    /// 知らせる流れを閉じる。
    /// </summary>
    public void Dispose() => _changed.Dispose();

    /// <summary>
    /// 設定ファイルを読む。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>読んだ設定。null と書かれた項目は既定値にする。</returns>
    /// <exception cref="JsonException">中身が壊れているとき。</exception>
    /// <exception cref="IOException">読めなかったとき。</exception>
    /// <exception cref="UnauthorizedAccessException">読む権限が無いとき。</exception>
    private static AppSettings Read(AppPaths paths)
    {
        var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.SettingsFile), JsonOptions)
            ?? throw new JsonException("設定の中身が null です。");

        // null と書かれた項目は、書かれていない項目と同じく既定値にする
        return loaded with
        {
            ShowHotkey = loaded.ShowHotkey ?? AppSettings.DefaultShowHotkey,
            StashHotkey = loaded.StashHotkey ?? AppSettings.DefaultStashHotkey,
        };
    }

    /// <summary>
    /// 自動の更新を切っているなら、前に選んだ更新も取り消す。残すと、後で自動の更新を戻したときに、その版へ入れ替わってしまう。
    /// 利用者がファイルを手で書き換えて切ることもあるので、保存するときだけでなく、起動して読むときにも行う。
    /// </summary>
    /// <param name="settings">設定。</param>
    /// <returns>取り消した後の設定。</returns>
    private static AppSettings DropApprovalIfOff(AppSettings settings) =>
        settings.AutoUpdate ? settings : settings with { ApprovedVersion = null };

    /// <summary>
    /// 更新を取り消したことを、ファイルにも書く。書けなくても、自動の更新を切っている間は入れ替わらないので、ログに残すだけにする。
    /// </summary>
    private void SaveDroppedApproval()
    {
        try
        {
            Save(Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "選んであった更新の取り消しを、設定に書けませんでした。ファイル: {Path}", paths.SettingsFile);
        }
    }

    /// <summary>
    /// 保存の前に、ファイルの今の中身を読む。起動時に読めなかったファイルも、利用者が直していれば読み直した中身を使う。
    /// ファイルが無いとき、読めないときは、今の設定を使い、上書きする前に別の名前で残すよう印を付ける。
    /// 読めないファイルには自動の更新を切ったつもりの書き間違いがあるかもしれないので、前に選んだ更新は取り消す。
    /// </summary>
    /// <returns>変更の元にする設定。</returns>
    private AppSettings ReadLatest()
    {
        if (!File.Exists(paths.SettingsFile))
            return Current;

        try
        {
            return DropApprovalIfOff(Read(paths));
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "保存の前に設定を読み直せないため、今の設定を元にします。ファイル: {Path}", paths.SettingsFile);
            _loadFailed = true;
            return Current with { ApprovedVersion = null };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "保存の前に設定を読み直せないため、今の設定を元にします。ファイル: {Path}", paths.SettingsFile);
            _loadFailed = true;
            return Current with { ApprovedVersion = null };
        }
    }

    /// <summary>
    /// 読み込めなかったファイルを、初めて上書きする前に別の名前で残す。利用者が後から中身を直して戻せるようにする。
    /// </summary>
    private void BackUpUnreadableFile()
    {
        if (!_loadFailed || !File.Exists(paths.SettingsFile))
            return;

        // 同じ秒に起動し直したときや、時計を戻したときも、前に残したファイルを上書きしない
        var stem = $"{paths.SettingsFile}.broken-{DateTime.Now:yyyyMMdd-HHmmss}";
        var backup = stem;
        for (var i = 2; ; i++)
        {
            try
            {
                File.Copy(paths.SettingsFile, backup, overwrite: false);
                break;
            }
            catch (IOException) when (File.Exists(backup) && i < 100)
            {
                backup = $"{stem}-{i}";
            }
        }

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
