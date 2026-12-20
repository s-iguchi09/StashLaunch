using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Shared;
using StashLaunch.Shared.Logging;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shell;
using System.Reflection;
using System.Windows;

namespace StashLaunch;

/// <summary>
/// アプリケーションの起動と終了。
/// </summary>
public partial class App : Application
{
    /// <summary>サービスを保持する汎用ホスト。2つ目の起動では作らない。</summary>
    private IHost? _host;

    /// <summary>
    /// 起動時の処理。1つ目の起動なら常駐を始め、2つ目なら1つ目の窓を出して終わる。
    /// </summary>
    /// <param name="e">起動イベントの引数。</param>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var paths = AppPaths.FromEnvironment();
        if (SingleInstanceGuard.TryAcquire(paths) is not { } singleInstance)
        {
            SingleInstanceGuard.RequestShow(paths);
            Shutdown();
            return;
        }

        _host = BuildHost(paths, singleInstance);
        var recorder = _host.Services.GetRequiredService<UnhandledExceptionRecorder>();
        recorder.Attach(this);
        WpfProviderInitializer.SetDefaultObservableSystem(recorder.Record);

        FluentTheme.Apply(this);
        _host.Start();
        _host.Services.GetRequiredService<ShellController>().Start();
        recorder.IsStartupCompleted = true;

        _host.Services.GetRequiredService<ILogger<App>>().LogInformation(
            "StashLaunch {Version} を起動しました。",
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
    }

    /// <summary>
    /// 終了時の処理。ホストを止め、サービスを破棄する。
    /// </summary>
    /// <param name="e">終了イベントの引数。</param>
    protected override void OnExit(ExitEventArgs e)
    {
        using (_host)
        {
            _host?.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }

        base.OnExit(e);
    }

    /// <summary>
    /// サービスを登録した汎用ホストを作る。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="singleInstance">多重起動の防止。</param>
    /// <returns>汎用ホスト。</returns>
    private IHost BuildHost(AppPaths paths, SingleInstanceGuard singleInstance)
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

        builder.Services.AddSingleton<Application>(this);
        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton(_ => singleInstance); // 終了時にホストが破棄するよう、ファクトリーで登録する
        builder.Services.AddSingleton<UnhandledExceptionRecorder>();
        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddMediator(typeof(App).Assembly);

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
