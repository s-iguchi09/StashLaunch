using StashLaunch.Features.Installation;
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
        // アンインストールの前に呼ばれたときは、後始末をして、ここで終わる
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => UninstallCleanup.RunForThisInstallation())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
