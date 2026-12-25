using StashLaunch.ShellExtension;
using System.IO;
using System.Xml.Linq;
using Windows.Management.Deployment;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューの項目を Windows に登録するパッケージ。本体と同じフォルダを、パッケージの置き場所として登録する。
/// </summary>
/// <remarks>
/// 今は開発者モードで、署名の無いパッケージとして登録する。署名したパッケージでの導入は、配布の準備のときに作る。
/// </remarks>
public class ContextMenuPackage
{
    /// <summary>パッケージの名前。Package/AppxManifest.xml の Identity と同じ値にする。</summary>
    private const string PackageName = "StashLaunch";

    /// <summary>パッケージの発行元。Package/AppxManifest.xml の Identity と同じ値にする。</summary>
    private const string Publisher = "CN=StashLaunch";

    /// <summary>パッケージに要るファイル。どれかが欠けていれば登録できない。</summary>
    private static readonly string[] RequiredFiles =
    [
        "AppxManifest.xml",
        "StashLaunch.ShellExtension.dll",
        Path.Combine("Assets", "Logo.png"),
    ];

    /// <summary>
    /// 本体のフォルダを置き場所として初期化する。
    /// </summary>
    public ContextMenuPackage()
        : this(AppContext.BaseDirectory)
    {
    }

    /// <summary>
    /// パッケージの置き場所を指定して初期化する。
    /// </summary>
    /// <param name="directory">パッケージの置き場所(本体のフォルダ)。</param>
    public ContextMenuPackage(string directory) =>
        Directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

    /// <summary>パッケージの置き場所(本体のフォルダ)。</summary>
    public string Directory { get; }

    /// <summary>
    /// 欠けているファイルを返す。
    /// </summary>
    /// <returns>欠けているファイル(置き場所からの相対パス)。無ければ空。</returns>
    public virtual IReadOnlyList<string> FindMissingFiles() =>
        RequiredFiles.Where(file => !File.Exists(Path.Combine(Directory, file))).ToList();

    /// <summary>
    /// 右クリックメニューの項目を隠すことにしているかを返す。
    /// </summary>
    /// <returns>隠すなら <see langword="true"/>。</returns>
    public virtual bool IsHidden() => File.Exists(RegisterProtocol.GetHiddenMarkerPath());

    /// <summary>
    /// 右クリックメニューの項目を隠すかどうかを決める。隠すときは空の印のファイルを作り、出すときは消す。
    /// DLL がメニューを出すたびにファイルがあるかを見るので、すぐに反映される。
    /// </summary>
    /// <param name="hidden">隠すなら <see langword="true"/>。</param>
    public virtual void SetHidden(bool hidden)
    {
        var marker = RegisterProtocol.GetHiddenMarkerPath();
        if (!hidden)
        {
            File.Delete(marker);
            return;
        }

        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllBytes(marker, []);
    }

    /// <summary>
    /// このフォルダのパッケージが登録されているかを返す。
    /// </summary>
    /// <returns>登録されていれば <see langword="true"/>。</returns>
    public virtual bool IsRegistered() =>
        FindPackages().Any(package => IsThisDirectory(package));

    /// <summary>
    /// このフォルダをパッケージとして登録する。ほかのフォルダの同じパッケージが登録されていれば、先に外す。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>登録の完了。</returns>
    public virtual async Task RegisterAsync(CancellationToken cancellationToken)
    {
        var manager = new PackageManager();
        foreach (var package in FindPackages(manager).Where(package => !IsThisDirectory(package)))
            await RemoveAsync(manager, package, cancellationToken);

        var options = new RegisterPackageOptions
        {
            // ForceAppShutdown は付けない。本体自身から登録すると、処理が戻らなくなることがあった
            DeveloperMode = true,
            ForceUpdateFromAnyVersion = true,
        };
        var result = await manager.RegisterPackageByUriAsync(new Uri(Path.Combine(Directory, "AppxManifest.xml")), options)
            .AsTask(cancellationToken);
        ThrowIfFailed(result);
    }

    /// <summary>
    /// このフォルダの登録と、置き場所のフォルダが無くなった登録を外す。ほかのフォルダの本体の登録は残す。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ほかのフォルダの登録が残っていれば <see langword="true"/>。</returns>
    public virtual async Task<bool> UnregisterAsync(CancellationToken cancellationToken)
    {
        var manager = new PackageManager();
        var othersRemain = false;
        foreach (var package in FindPackages(manager))
        {
            if (IsThisDirectory(package) || IsDirectoryGone(package))
                await RemoveAsync(manager, package, cancellationToken);
            else
                othersRemain = true;
        }

        return othersRemain;
    }

    /// <summary>
    /// アプリの更新や移動で、登録が古くなっているかを返す。
    /// </summary>
    /// <returns>
    /// このフォルダを前の版のまま登録しているか、登録してあるフォルダがもう無ければ <see langword="true"/>。
    /// 登録していないときと、まだあるほかのフォルダを登録しているときは <see langword="false"/>。
    /// </returns>
    public virtual bool IsOutdated()
    {
        var packages = FindPackages();
        if (packages.FirstOrDefault(IsThisDirectory) is { } own)
        {
            var version = own.Id.Version;
            return new Version(version.Major, version.Minor, version.Build, version.Revision) != ReadManifestVersion();
        }

        return packages.Count > 0 && packages.All(IsDirectoryGone);
    }

    /// <summary>
    /// このフォルダのマニフェストに書かれた版を読む。
    /// </summary>
    /// <returns>版(4桁)。</returns>
    internal Version ReadManifestVersion() =>
        Version.Parse(XDocument.Load(Path.Combine(Directory, "AppxManifest.xml")).Root!
            .Elements().Single(element => element.Name.LocalName == "Identity")
            .Attribute("Version")!.Value);

    /// <summary>
    /// 登録を外す。開発者モードで登録したパッケージなので、フォルダの中のファイルは消えない。
    /// </summary>
    /// <param name="manager">パッケージの管理。</param>
    /// <param name="package">外すパッケージ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>外し終えたら完了するタスク。</returns>
    private static async Task RemoveAsync(PackageManager manager, Windows.ApplicationModel.Package package, CancellationToken cancellationToken)
    {
        var result = await manager.RemovePackageAsync(package.Id.FullName, RemovalOptions.PreserveApplicationData)
            .AsTask(cancellationToken);
        ThrowIfFailed(result);
    }

    /// <summary>
    /// 今のユーザーに登録されている、このパッケージを探す。
    /// </summary>
    /// <param name="manager">パッケージの管理。無ければ作る。</param>
    /// <returns>見つかったパッケージ。</returns>
    private static List<Windows.ApplicationModel.Package> FindPackages(PackageManager? manager = null) =>
        (manager ?? new PackageManager()).FindPackagesForUser(string.Empty, PackageName, Publisher).ToList();

    /// <summary>
    /// パッケージの置き場所が、このフォルダかを調べる。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <returns>このフォルダなら <see langword="true"/>。</returns>
    private bool IsThisDirectory(Windows.ApplicationModel.Package package) =>
        string.Equals(FindDirectory(package), Directory, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// パッケージの置き場所のフォルダが、無くなったとはっきりわかるかを調べる。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <returns>無くなっていれば <see langword="true"/>。フォルダがあるときと、読めずに確かめられないときは <see langword="false"/>。</returns>
    private static bool IsDirectoryGone(Windows.ApplicationModel.Package package)
    {
        try
        {
            return IsDirectoryGone(package.InstalledPath);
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
    /// フォルダが、無くなったとはっきりわかるかを調べる。
    /// </summary>
    /// <remarks><see cref="System.IO.Directory.Exists"/> は、読む権限が無いときも <see langword="false"/> を返すので使わない。</remarks>
    /// <param name="directory">フォルダ。</param>
    /// <returns>無くなっていれば <see langword="true"/>。</returns>
    internal static bool IsDirectoryGone(string directory)
    {
        try
        {
            File.GetAttributes(directory);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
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
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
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
