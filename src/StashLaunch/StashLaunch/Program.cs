using StashLaunch.Features.Installation;
using StashLaunch.Features.Updating;
using StashLaunch.Shared;
using Velopack;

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
        // 取得しておいた新しい版があれば、入れ替えてから起動し直す
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => UninstallCleanup.RunForThisInstallation())
            .OnBeforeUpdateFastCallback(_ => UpdateStartup.BackUpDatabase())
            .SetAutoApplyOnStartup(UpdateStartup.CanApply(AppPaths.FromEnvironment()))
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
