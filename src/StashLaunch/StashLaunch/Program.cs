using StashLaunch.Features.Installation;
using StashLaunch.Features.Updating;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using Velopack;
using Velopack.Locators;

namespace StashLaunch;

/// <summary>
/// 実行の入り口。
/// </summary>
internal static class Program
{
    /// <summary>
    /// インストーラーからの呼び出しならその処理だけをして終わり、そうでなければアプリを始める。
    /// </summary>
    [STAThread]
    private static void Main()
    {
        // アンインストールや更新の前に呼ばれたときは、その処理をして、ここで終わる。
        // ダウンロードしておいた新しい版があれば、入れ替えてから起動し直す
        try
        {
            AppPaths.FixEnvironment();
            var executable = Kernel32.GetProcessPath(Environment.ProcessId) ?? Environment.ProcessPath!;
            var locator = VelopackLocator.CreateDefaultForPlatform();
            var current = VelopackAppUpdater.ToVersion(locator.CurrentlyInstalledVersion);
            var downloaded = VelopackAppUpdater.ToVersion(locator.GetLatestLocalFullPackage()?.Version);
            VelopackApp.Build()
                .SetLocator(locator)
                .OnBeforeUninstallFastCallback(_ => UninstallCleanup.RunForThisInstallation())
                .OnBeforeUpdateFastCallback(_ => UpdateStartup.BackUpDatabase())
                .SetAutoApplyOnStartup(UpdateStartup.CanApply(AppPaths.FromEnvironment(), executable, current, downloaded))
                .Run();
        }
        catch (Exception ex)
        {
            // Update.exe が壊れているときや、実行を止められたときなど。入れ替えられなくても、今の版のまま使えるようにする
            UpdateStartup.LogFailure(ex);
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
