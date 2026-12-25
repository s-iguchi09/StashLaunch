using Microsoft.Extensions.Logging;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.Startup;
using StashLaunch.Shared;
using StashLaunch.Shared.Logging;

namespace StashLaunch.Features.Installation;

/// <summary>
/// アンインストールの前に、Windows への登録を外す。利用者のデータ(設定、Stash、ログ)は残す。
/// </summary>
/// <remarks>
/// 常駐を始めていない別のプロセスで、インストーラーから呼ばれる。サービスのホストは無いので、要求(IMediator)を通さない。
/// </remarks>
/// <param name="package">右クリックメニューのパッケージ。</param>
/// <param name="startup">Windows の起動時に始める登録。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class UninstallCleanup(ContextMenuPackage package, IStartupEntry startup, ILogger<UninstallCleanup> logger)
{
    /// <summary>右クリックメニューの登録を外すのを待つ長さ。Velopack は 30 秒で打ち切るので、それより短くする。</summary>
    private static readonly TimeSpan UnregisterTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// 今のフォルダに入れてあるものの後始末をする。
    /// </summary>
    public static void RunForThisInstallation()
    {
        var paths = AppPaths.FromEnvironment();
        using var loggers = LoggerFactory.Create(builder => builder.AddProvider(new FileLoggerProvider(paths.LogDirectory, TimeProvider.System)));
        new UninstallCleanup(new ContextMenuPackage(), new RunKeyStartupEntry(paths), loggers.CreateLogger<UninstallCleanup>()).Run();
    }

    /// <summary>
    /// 登録を外す。1つに失敗しても、残りを続ける。
    /// </summary>
    public void Run()
    {
        Try("Windows の起動時に始める登録", RemoveStartup);
        Try("右クリックメニュー", RemoveContextMenu);
    }

    /// <summary>
    /// Windows の起動時に始める登録を消す。別のフォルダの本体の登録は残す。
    /// </summary>
    private void RemoveStartup()
    {
        if (string.Equals(startup.Read(), SetStartupEnabledCommandHandler.CommandLine, StringComparison.OrdinalIgnoreCase))
            startup.Delete();
    }

    /// <summary>
    /// 右クリックメニューのパッケージの登録を外し、隠す印を消す。別のフォルダの本体が登録したものがあれば、印は残す。
    /// </summary>
    private void RemoveContextMenu()
    {
        // UI スレッドで待っても固まらないよう、別のスレッドで動かす
        var othersRemain = Task.Run(() => package.UnregisterAsync(CancellationToken.None)).WaitAsync(UnregisterTimeout).GetAwaiter().GetResult();
        if (!othersRemain)
            package.SetHidden(false);
    }

    /// <summary>
    /// 後始末を1つ行い、失敗したらログに残す。
    /// </summary>
    /// <param name="name">ログに書く名前。</param>
    /// <param name="action">後始末。</param>
    private void Try(string name, Action action)
    {
        try
        {
            action();
            logger.LogInformation("アンインストールの後始末をしました。{Name}", name);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "アンインストールの後始末ができませんでした。{Name}", name);
        }
    }
}
