using Microsoft.Win32;
using System.IO;
using Windows.Management.Deployment;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューのパッケージを、Windows のパッケージの管理で登録したり外したりする。
/// </summary>
public sealed class WindowsPackageDeployment : IPackageDeployment
{
    /// <summary>パッケージの名前。Package/AppxManifest.xml の Identity と同じ値にする。</summary>
    private const string PackageName = "StashLaunch";

    /// <summary>パッケージの発行元。Package/AppxManifest.xml の Identity と同じ値にする。</summary>
    private const string Publisher = "CN=StashLaunch";

    /// <summary>開発者モードかどうかの値の名前。</summary>
    private const string DeveloperModeValue = "AllowDevelopmentWithoutDevLicense";

    /// <summary>
    /// 署名の無いパッケージを登録できる、開発者モードかどうかを調べる。組織の方針で決められていれば、それに従う。
    /// </summary>
    /// <returns>開発者モードなら <see langword="true"/>。</returns>
    public bool IsDeveloperMode()
    {
        using var policy = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Appx");
        using var setting = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock");
        return (policy?.GetValue(DeveloperModeValue) ?? setting?.GetValue(DeveloperModeValue)) is 1;
    }

    /// <summary>
    /// 今のユーザーに登録されている、このアプリのパッケージを探す。
    /// </summary>
    /// <returns>見つかったパッケージ。</returns>
    public IReadOnlyList<RegisteredPackage> Find() =>
        new PackageManager().FindPackagesForUser(string.Empty, PackageName, Publisher)
            .Select(package => new RegisteredPackage(package.Id.FullName, FindDirectory(package), IsDirectoryGone(package), GetVersion(package)))
            .ToList();

    /// <summary>
    /// フォルダを、開発者モードでパッケージとして登録する。
    /// </summary>
    /// <param name="directory">マニフェストのあるフォルダ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>登録し終えたら完了するタスク。</returns>
    public async Task RegisterAsync(string directory, CancellationToken cancellationToken)
    {
        var options = new RegisterPackageOptions
        {
            // ForceAppShutdown は付けない。本体自身から登録すると、処理が戻らなくなることがあった
            DeveloperMode = true,
            ForceUpdateFromAnyVersion = true,
        };
        var result = await new PackageManager().RegisterPackageByUriAsync(new Uri(Path.Combine(directory, "AppxManifest.xml")), options)
            .AsTask(cancellationToken);
        ThrowIfFailed(result);
    }

    /// <summary>
    /// 登録を外す。開発者モードで登録したパッケージなので、フォルダの中のファイルは消えない。
    /// </summary>
    /// <param name="fullName">外すパッケージの完全な名前。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>外し終えたら完了するタスク。</returns>
    public async Task RemoveAsync(string fullName, CancellationToken cancellationToken)
    {
        var result = await new PackageManager().RemovePackageAsync(fullName, RemovalOptions.PreserveApplicationData)
            .AsTask(cancellationToken);
        ThrowIfFailed(result);
    }

    /// <summary>
    /// パッケージの版を読む。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <returns>版(4桁)。</returns>
    private static Version GetVersion(Windows.ApplicationModel.Package package)
    {
        var version = package.Id.Version;
        return new(version.Major, version.Minor, version.Build, version.Revision);
    }

    /// <summary>
    /// パッケージの置き場所のフォルダが、無くなったとはっきりわかるかを調べる。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <returns>無くなっていれば <see langword="true"/>。フォルダがあるときと、読めずに確かめられないときは <see langword="false"/>。</returns>
    private static bool IsDirectoryGone(Windows.ApplicationModel.Package package)
    {
        try
        {
            return ContextMenuPackage.IsDirectoryGone(package.InstalledPath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    /// <summary>
    /// パッケージの置き場所を調べる。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <returns>置き場所。わからなければ <see langword="null"/>。</returns>
    private static string? FindDirectory(Windows.ApplicationModel.Package package)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(package.InstalledPath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException
            or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // 置き場所のフォルダが消えているときなど
            return null;
        }
    }

    /// <summary>
    /// 失敗していたら、Windows が返した理由を例外にして投げる。
    /// </summary>
    /// <param name="result">パッケージの操作の結果。</param>
    private static void ThrowIfFailed(DeploymentResult result)
    {
        if (result.ExtendedErrorCode is { } error && error.HResult != 0)
            throw new InvalidOperationException(result.ErrorText, error);
    }
}
