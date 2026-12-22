using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.Settings;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared;
using StashLaunch.Shared.Logging;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.Reflection;
using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// 常駐の開始と終了。サービスを登録した汎用ホストを持つ。
/// </summary>
public sealed class ShellHost : IDisposable
{
    /// <summary>サービスを保持する汎用ホスト。</summary>
    private readonly IHost _host;

    /// <summary>
    /// 汎用ホストを持って初期化する。
    /// </summary>
    /// <param name="host">汎用ホスト。</param>
    private ShellHost(IHost host) => _host = host;

    /// <summary>
    /// 1つ目の起動なら常駐を始める。2つ目なら1つ目の窓を出すよう頼み、何も始めない。
    /// </summary>
    /// <param name="application">アプリケーション。</param>
    /// <returns>始めた常駐。2つ目の起動なら <see langword="null"/>。</returns>
    public static ShellHost? Start(Application application)
    {
        var paths = AppPaths.FromEnvironment();
        var singleInstance = SingleInstanceGuard.TryAcquire(paths);

        // 1つ目に頼めなかったときは、1つ目が終わりかけていることがあるので、もう一度だけ目印を取りに行く
        if (singleInstance is null && !SingleInstanceGuard.RequestShow(paths))
            singleInstance = SingleInstanceGuard.TryAcquire(paths);
        if (singleInstance is null)
            return null;

        var host = BuildHost(application, paths, singleInstance);
        var recorder = host.Services.GetRequiredService<UnhandledExceptionRecorder>();
        recorder.Attach(application);
        WpfProviderInitializer.SetDefaultObservableSystem(recorder.Record);

        FluentTheme.Apply(application);
        host.Start();
        host.Services.GetRequiredService<ShellController>().Start();
        recorder.IsStartupCompleted = true;

        host.Services.GetRequiredService<ILogger<ShellHost>>().LogInformation(
            "StashLaunch {Version} を起動しました。",
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
        return new ShellHost(host);
    }

    /// <summary>
    /// 汎用ホストを止め、サービスを破棄する。
    /// </summary>
    public void Dispose()
    {
        using (_host)
        {
            _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// サービスを登録した汎用ホストを作る。
    /// </summary>
    /// <param name="application">アプリケーション。</param>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="singleInstance">多重起動の防止。</param>
    /// <returns>汎用ホスト。</returns>
    private static IHost BuildHost(Application application, AppPaths paths, SingleInstanceGuard singleInstance)
    {
        // appsettings.json や環境変数など、ホスト既定の構成は使わない
        var builder = Host.CreateEmptyApplicationBuilder(null);

        // 動作確認のときは、環境変数で細かいログまで出せる
        var level = Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("STASHLAUNCH_LOG_LEVEL"), ignoreCase: true, out var value)
            ? value
            : LogLevel.Information;
        builder.Logging.SetMinimumLevel(level);
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Services.AddSingleton<ILoggerProvider>(_ => new FileLoggerProvider(paths.LogDirectory, TimeProvider.System));

        builder.Services.AddSingleton(application);
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(_ => singleInstance); // 終了時にホストが破棄するよう、ファクトリーで登録する
        builder.Services.AddSingleton<UnhandledExceptionRecorder>();
        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<StashDatabase>();
        builder.Services.AddSingleton<IconCache>();
        builder.Services.AddSingleton<IItemLauncher, ShellItemLauncher>();
        builder.Services.AddSingleton<AppIndex>();
        builder.Services.AddSingleton<IndexerService>();
        builder.Services.AddMediator(typeof(ShellHost).Assembly);

        builder.Services.AddSingleton(_ => new ShellMessageWindow(SingleInstanceGuard.GetMessageWindowTitle(paths)));
        builder.Services.AddSingleton<GlobalHotkeyService>();
        builder.Services.AddSingleton<TrayIconService>();
        builder.Services.AddSingleton<MainWindowViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddSingleton<LauncherWindowService>();
        builder.Services.AddSingleton<ILauncherWindow>(services => services.GetRequiredService<LauncherWindowService>());
        builder.Services.AddSingleton<ShellController>();

        return builder.Build();
    }
}
