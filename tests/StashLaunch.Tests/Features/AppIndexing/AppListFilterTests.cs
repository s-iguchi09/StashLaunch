using StashLaunch.Features.AppIndexing;

namespace StashLaunch.Tests.Features.AppIndexing;

/// <summary>
/// <see cref="AppListFilter"/> のテスト。
/// </summary>
public class AppListFilterTests
{
    /// <summary>Windows に登録されている、アンインストールの命令。</summary>
    private static readonly string[] UninstallCommands =
    [
        @"C:\Apps\Line\LineUnInst.exe",
        @"""C:\Apps\Zoom App\Installer.exe"" /uninstall",
        @"C:\Program Files\No Quote\unins000.exe /remove",
        @"""C:\Apps\uTorrent.exe"" /UNINSTALL",
        @"MsiExec.exe /I{6178C0C7-8EA8-458F-8060-E49E500A666F}",
    ];

    /// <summary>アプリとして動くものだけを並べ、説明書、Web サイト、フォルダは外す。</summary>
    /// <param name="target">リンク先。</param>
    /// <param name="expected">並べるかどうか。</param>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("::{52205FD8-5DFB-447D-801A-D0B52F2E83E1}", true)]
    [InlineData("steam://rungameid/1454400", true)]
    [InlineData(@"C:\Program Files\App\App.EXE", true)]
    [InlineData(@"C:\WINDOWS\system32\eventvwr.msc", true)]
    [InlineData(@"C:\Tools\run.cmd", true)]
    [InlineData(@"C:\Tools\business.hta", true)]
    [InlineData(@"C:\Tools\remote.rdp", true)]
    [InlineData("https://nodejs.org/", false)]
    [InlineData("http://docs.example.com/index.html", false)]
    [InlineData(@"C:\Program Files\App\readme.txt", false)]
    [InlineData(@"C:\Program Files\App\help.chm", false)]
    [InlineData(@"C:\Program Files\App\Website.url", false)]
    [InlineData(@"C:\Users\user\Downloads", false)]
    [InlineData(@"C:\Users\user\.config", false)]
    [InlineData(@"\\server\share\manual.pdf", false)]
    public void IsApp_リンク先の種類で見分ける(string? target, bool expected) =>
        AppListFilter.IsApp(target, null, UninstallCommands).Should().Be(expected);

    /// <summary>登録されたアンインストールの命令と、実行ファイルも引数も同じものだけを外す。</summary>
    /// <param name="target">リンク先。</param>
    /// <param name="arguments">引数。</param>
    /// <param name="expected">並べるかどうか。</param>
    [Theory]
    [InlineData(@"c:\apps\line\lineuninst.exe", "", false)]
    [InlineData(@"C:\Apps\Zoom App\Installer.exe", " /uninstall ", false)]
    [InlineData(@"C:\Program Files\No Quote\unins000.exe", "/remove", false)]
    [InlineData(@"C:\Apps\uTorrent.exe", "", true)]
    [InlineData(@"C:\Apps\uTorrent.exe", null, true)]
    [InlineData(@"C:\Apps\Line\LineUnInst.exe", "/open", true)]
    [InlineData(@"C:\Apps\Line\LineUnInst", "", false)]
    [InlineData(@"C:\Windows\System32\msiexec.exe", "/x {6178C0C7-8EA8-458F-8060-E49E500A666F}", false)]
    [InlineData(@"C:\Windows\System32\msiexec.exe", "/i C:\\setup.msi", true)]
    [InlineData(@"C:\Windows\System32\msiexec.exe", "REBOOT=ReallySuppress /x {6178C0C7-8EA8-458F-8060-E49E500A666F}", false)]
    [InlineData(@"C:\Windows\System32\msiexec.exe", "/x{6178C0C7-8EA8-458F-8060-E49E500A666F}", false)]
    [InlineData(@"C:\Windows\System32\msiexec.exe", "/i \"C:\\a /x b\\setup.msi\"", true)]
    [InlineData(@"C:\Windows\System32\msiexec.exe", "/i C:\\dir/x\\setup.msi", true)]
    public void IsApp_アンインストーラーだけを外す(string target, string? arguments, bool expected) =>
        AppListFilter.IsApp(target, arguments, UninstallCommands).Should().Be(expected);

    /// <summary>変更と削除を同じアプリで行い、引数でも区別しないものは、アンインストールの命令として数えない。</summary>
    /// <param name="uninstall">アンインストールの命令。</param>
    /// <param name="modify">変更の命令。</param>
    /// <param name="expected">管理用のアプリかどうか。</param>
    [Theory]
    [InlineData(@"""C:\Qt\MaintenanceTool.exe""", @"""C:\Qt\MaintenanceTool.exe""", true)]
    [InlineData(@"C:\Qt\MaintenanceTool.exe", @"""C:\Qt\MaintenanceTool.exe"" --updater", true)]
    [InlineData(@"C:\Apps\setup.exe", @"C:\Apps\setup.exe-helper.exe /modify", false)]
    [InlineData(@"""C:\Tools\runner.exe"" ""C:\Tools\remove.exe""", @"""C:\Tools\runner.exe"" ""C:\Tools\remove.exe"" /modify", false)]
    [InlineData(@"C:\Tools\runner.exe C:\Tools\remove.exe", @"C:\Tools\runner.exe C:\Tools\remove.exe /modify", false)]
    [InlineData("cmd", "cmd /modify", false)]
    [InlineData(@"C:\Apps\LineUnInst.exe", null, false)]
    [InlineData(@"C:\Apps\unins000.exe", @"C:\Apps\setup.exe", false)]
    [InlineData(@"""C:\Apps\setup.exe"" /uninstall", @"""C:\Apps\setup.exe"" /modify", false)]
    public void IsManagementApp_変更と同じ実行ファイルを開くだけなら数えない(string uninstall, string? modify, bool expected) =>
        UninstallCommandReader.IsManagementApp(uninstall, modify).Should().Be(expected);
}
