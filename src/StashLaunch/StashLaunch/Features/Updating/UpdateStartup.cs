using Microsoft.Extensions.Logging;
using StashLaunch.Features.Settings;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using StashLaunch.Shared.Logging;
using StashLaunch.Shell;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 常駐を始める前に行う、更新の処理。
/// </summary>
public static class UpdateStartup
{
    /// <summary>
    /// ダウンロードしておいた新しい版に、今の起動で入れ替えてよいかを調べる。
    /// </summary>
    /// <remarks>
    /// 入れ替えるときは、導入先で動いている本体がすべて止められる。常駐しているときの2つ目の起動では、入れ替えない。
    /// データの置き場所を変えて起動した本体も止められるので、同じ実行ファイルのプロセスがあるときも入れ替えない。
    /// 1桁目か2桁目が上がった版は、利用者が選んだときだけ入れ替える。
    /// </remarks>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="executable">今動いている実行ファイルの絶対パス。</param>
    /// <param name="current">今の版(3桁)。インストーラーで入れたものでなければ <see langword="null"/>。</param>
    /// <param name="downloaded">ダウンロードしておいた一番新しい版(3桁)。なければ <see langword="null"/>。</param>
    /// <returns>入れ替えてよければ <see langword="true"/>。</returns>
    public static bool CanApply(AppPaths paths, string executable, Version? current, Version? downloaded) =>
        current is not null
        && downloaded is not null
        && !Kernel32.HasPackageIdentity()
        && !SingleInstanceGuard.IsRunning(paths)
        && !SingleInstanceGuard.HasOtherProcess(executable)
        && SettingsStore.ReadBeforeStart(paths) is { AutoUpdate: true } settings
        && UpdatePolicy.CanApplyOnStartup(current, downloaded, settings.ApprovedVersion);

    /// <summary>
    /// 新しい版に入れ替える前に、データベースの控えを取る。取れなくても入れ替えは続くので、ログに残す。
    /// </summary>
    public static void BackUpDatabase()
    {
        var paths = AppPaths.FromEnvironment();
        using var loggers = CreateLoggers(paths);
        var logger = loggers.CreateLogger(typeof(UpdateStartup));
        try
        {
            if (new DatabaseBackup(paths, TimeProvider.System).Create() is { } file)
                logger.LogInformation("新しい版に更新する前に、データベースの控えを取りました。ファイル: {Path}", file);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "新しい版に更新する前に、データベースの控えを取れませんでした。");
        }
    }

    /// <summary>
    /// 起動のときの Velopack の処理に失敗したことを、ログに残す。
    /// </summary>
    /// <param name="exception">失敗の理由。</param>
    public static void LogFailure(Exception exception)
    {
        using var loggers = CreateLoggers(AppPaths.FromEnvironment());
        loggers.CreateLogger(typeof(UpdateStartup)).LogError(exception, "新しい版に更新できなかったので、今の版のまま起動します。");
    }

    /// <summary>
    /// 常駐を始める前に使う、ログの出力先を作る。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>ログの出力先を作るもの。</returns>
    private static ILoggerFactory CreateLoggers(AppPaths paths) =>
        LoggerFactory.Create(builder => builder.AddProvider(new FileLoggerProvider(paths.LogDirectory, TimeProvider.System)));
}
