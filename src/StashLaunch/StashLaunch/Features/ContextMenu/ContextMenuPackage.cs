using Microsoft.Win32;
using StashLaunch.ShellExtension;
using System.IO;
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
    public virtual bool IsHidden()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegisterProtocol.SettingsKeyPath);
        return key?.GetValue(RegisterProtocol.HiddenValueName) is int value && value != 0;
    }

    /// <summary>
    /// 右クリックメニューの項目を隠すかどうかを決める。DLL がメニューを出すたびに読むので、すぐに反映される。
    /// </summary>
    /// <param name="hidden">隠すなら <see langword="true"/>。</param>
    public virtual void SetHidden(bool hidden)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RegisterProtocol.SettingsKeyPath);
        key.SetValue(RegisterProtocol.HiddenValueName, hidden ? 1 : 0, RegistryValueKind.DWord);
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
    /// このパッケージの登録を外す。どのフォルダのものでも外す。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>外し終えたら完了するタスク。</returns>
    public virtual async Task UnregisterAsync(CancellationToken cancellationToken)
    {
        var manager = new PackageManager();
        foreach (var package in FindPackages(manager))
            await RemoveAsync(manager, package, cancellationToken);
    }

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
    private bool IsThisDirectory(Windows.ApplicationModel.Package package)
    {
        try
        {
            return string.Equals(Path.TrimEndingDirectorySeparator(package.InstalledPath), Directory, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // 置き場所のフォルダが消えているときなど
            return false;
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
