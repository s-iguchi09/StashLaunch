using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.EasyRegister;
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
    /// 1つ目の起動なら常駐を始める。2つ目なら1つ目のウィンドウを開くよう頼み、何も始めない。
    /// </summary>
    /// <param name="application">アプリケーション。</param>
    /// <param name="arguments">コマンドラインの引数。</param>
    /// <returns>始めた常駐。2つ目の起動なら <see langword="null"/>。</returns>
    public static ShellHost? Start(Application application, IReadOnlyList<string> arguments)
    {
        if (RelaunchOutsidePackage(arguments))
            return null;

        var paths = AppPaths.FromEnvironment();

        // 右クリックメニューから常駐だけを頼まれたときは、すでに常駐していればウィンドウを開かずに終わる
        var background = arguments.Contains(ShellExtension.RegisterProtocol.BackgroundArgument, StringComparer.OrdinalIgnoreCase);
        var singleInstance = SingleInstanceGuard.AcquireOrNotify(paths, requestsShow: !background);
        if (singleInstance is null)
            return null;

        var host = BuildHost(application, paths, singleInstance);
        var recorder = host.Services.GetRequiredService<UnhandledExceptionRecorder>();
        recorder.Attach(application);

        // WpfProviderInitializer は使わない。画面の更新のたびに知らせを受ける仕組みも入り、ウィンドウを隠していても描画が続いて CPU を使うため
        ObservableSystem.RegisterUnhandledExceptionHandler(recorder.Record);
        ObservableSystem.DefaultTimeProvider = new WpfDispatcherTimeProvider();

        FluentTheme.Apply(application);
        host.Start();
        host.Services.GetRequiredService<ShellController>().Start();
        recorder.IsStartupCompleted = true;

        host.Services.GetRequiredService<ILogger<ShellHost>>().LogInformation(
            "StashLaunch {Version} を起動しました。",
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

        // 右クリックメニューから起動されたときに、パッケージの環境に入ったままだと %AppData% への書き込みが別の場所へ移されることがある
        if (Shared.Interop.Kernel32.HasPackageIdentity())
            host.Services.GetRequiredService<ILogger<ShellHost>>().LogWarning("パッケージの環境で動いています。データの置き場所が移されることがあります。");
        return new ShellHost(host);
    }

    /// <summary>
    /// パッケージの環境で起動されたときは、自分を起動し直して、外で動かす。
    /// </summary>
    /// <remarks>
    /// 右クリックメニューの DLL はパッケージの COM の代理プロセスで動くので、そこから起動された本体もパッケージの環境に入る。
    /// そのままでは %AppData% への書き込みが別の場所へ移され、本体から起動するアプリもパッケージの環境に入る。
    /// 自分で起動し直しても同じ環境に入るので、デスクトップのエクスプローラーに起動を頼む。
    /// </remarks>
    /// <param name="arguments">コマンドラインの引数。</param>
    /// <returns>起動し直したので、この本体は終わる場合に <see langword="true"/>。</returns>
    private static bool RelaunchOutsidePackage(IReadOnlyList<string> arguments)
    {
        // 起動し直してもまだ中にいるときは、繰り返さずにそのまま動く(警告をログに出す)
        if (!Shared.Interop.Kernel32.HasPackageIdentity() || arguments.Contains(RelaunchedArgument, StringComparer.OrdinalIgnoreCase))
            return false;

        try
        {
            var line = string.Join(' ', arguments.Append(RelaunchedArgument).Select(argument => $"\"{argument}\""));
            Shared.Interop.ShellLauncher.Start(Environment.ProcessPath!, line);
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // 起動し直せなければ、このまま動く
            return false;
        }
    }

    /// <summary>パッケージの環境から起動し直したことを示す引数。</summary>
    private const string RelaunchedArgument = "--relaunched";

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
        builder.Services.AddSingleton<HotkeyFallbackNotifier>();
        builder.Services.AddSingleton<SettingsWindowService>();
        builder.Services.AddSingleton<ISettingsWindow>(services => services.GetRequiredService<SettingsWindowService>());
        builder.Services.AddSingleton<IFolderPicker, FolderPickerService>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<StashDatabase>();
        builder.Services.AddSingleton<IconCache>();
        builder.Services.AddSingleton<IClipboardReader, ClipboardReader>();
        builder.Services.AddSingleton<ExplorerSelectionReader>();
        builder.Services.AddSingleton<IItemLauncher, ShellItemLauncher>();
        builder.Services.AddSingleton<AppIndex>();
        builder.Services.AddSingleton<IndexerService>();
        builder.Services.AddSingleton<ContextMenuPackage>();
        builder.Services.AddSingleton<Features.Startup.IStartupEntry, Features.Startup.RunKeyStartupEntry>();
        builder.Services.AddSingleton<ContextMenuPipeService>();
        builder.Services.AddHostedService(services => services.GetRequiredService<ContextMenuPipeService>());
        builder.Services.AddSingleton<Features.Updating.IAppUpdater, Features.Updating.VelopackAppUpdater>();
        builder.Services.AddSingleton<Features.Updating.UpdateOffer>();
        builder.Services.AddHostedService<Features.Updating.UpdateCheckService>();
        builder.Services.AddMediator(typeof(ShellHost).Assembly);

        builder.Services.AddSingleton(_ => new ShellMessageWindow(SingleInstanceGuard.GetMessageWindowTitle(paths)));
        builder.Services.AddSingleton<GlobalHotkeyService>();
        builder.Services.AddSingleton<MouseSummonService>();
        builder.Services.AddSingleton<InputSummonService>();
        builder.Services.AddSingleton<TrayMenuViewModel>();
        builder.Services.AddSingleton<TrayIconService>();
        builder.Services.AddSingleton<MainWindowViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddSingleton<LauncherWindowService>();
        builder.Services.AddSingleton<ILauncherWindow>(services => services.GetRequiredService<LauncherWindowService>());
        builder.Services.AddSingleton<ShellController>();
        builder.Services.AddSingleton<IShellIntake>(services => services.GetRequiredService<ShellController>());

        return builder.Build();
    }
}
