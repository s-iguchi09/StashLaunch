using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using StashLaunch.ShellExtension;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Xml.Linq;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューの項目の、Windows への登録。本体と同じフォルダを、パッケージの置き場所として登録する。
/// </summary>
/// <remarks>
/// 署名の無いパッケージは、開発者モードでなければ登録できない。そのときは、「その他のオプションを確認」で開く従来のメニューに登録する。
/// パッケージの項目は従来のメニューにも出るので、両方に登録したままにはしない。
/// 切り替えは途中で止まることがあるので、従来の登録を先に用意してから進め、途中の状態は <see cref="IsOutdated"/> で見つけて、次の起動で直す。
/// </remarks>
public class ContextMenuPackage
{
    /// <summary>パッケージに要るファイル。どれかが欠けていれば登録できない。</summary>
    private static readonly string[] RequiredFiles =
    [
        "AppxManifest.xml",
        ClassicContextMenu.DllName,
        Path.Combine("Assets", "Logo.png"),
    ];

    /// <summary>従来のメニューへの登録。</summary>
    private readonly ClassicContextMenu _classic;

    /// <summary>パッケージを登録したり外したりするもの。</summary>
    private readonly IPackageDeployment _deployment;

    /// <summary>右クリックメニューの項目を隠す印のファイル。</summary>
    private readonly string _hiddenMarker;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger _logger;

    /// <summary>このフォルダのパッケージを外している、まだ終わらない処理の数。時間切れの後にもう一度行うと、重なることがある。</summary>
    private int _ownRemovals;

    /// <summary>このフォルダのパッケージを外している途中かどうか。一覧にまだ載っていても、これから消えるものとして扱う。</summary>
    private bool IsRemovingOwnPackage => Volatile.Read(ref _ownRemovals) > 0;

    /// <summary>
    /// 本体のフォルダを置き場所として初期化する。
    /// </summary>
    /// <param name="logger">ログの出力先。無ければ残さない。</param>
    public ContextMenuPackage(ILogger<ContextMenuPackage>? logger = null)
        : this(AppContext.BaseDirectory, new WindowsPackageDeployment(), Registry.CurrentUser, logger)
    {
    }

    /// <summary>
    /// 置き場所と、Windows への登録の方法を指定して初期化する。
    /// </summary>
    /// <param name="directory">パッケージの置き場所(本体のフォルダ)。</param>
    /// <param name="deployment">パッケージを登録したり外したりするもの。</param>
    /// <param name="currentUser">利用者ごとの設定を置くキー。</param>
    /// <param name="logger">ログの出力先。無ければ残さない。</param>
    /// <param name="hiddenMarker">項目を隠す印のファイル。省くと、右クリックメニューの DLL が見る場所。</param>
    internal ContextMenuPackage(string directory, IPackageDeployment deployment, RegistryKey currentUser, ILogger? logger = null, string? hiddenMarker = null)
    {
        _hiddenMarker = hiddenMarker ?? RegisterProtocol.GetHiddenMarkerPath();
        Directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        _deployment = deployment;
        _classic = new ClassicContextMenu(Directory, currentUser);
        _logger = logger ?? NullLogger.Instance;
    }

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
    public virtual bool IsHidden() => File.Exists(_hiddenMarker);

    /// <summary>
    /// 右クリックメニューの項目を隠すかどうかを決める。隠すときは空の印のファイルを作り、出すときは消す。
    /// DLL がメニューを出すたびにファイルがあるかを見るので、すぐに反映される。
    /// </summary>
    /// <param name="hidden">隠すなら <see langword="true"/>。</param>
    public virtual void SetHidden(bool hidden)
    {
        if (!hidden)
        {
            try
            {
                File.Delete(_hiddenMarker);
            }
            catch (DirectoryNotFoundException)
            {
                // データの置き場所を変えていると、既定のフォルダがまだ無いことがある。印も無いので、何もしなくてよい
            }

            return;
        }

        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(_hiddenMarker)!);
        File.WriteAllBytes(_hiddenMarker, []);
    }

    /// <summary>
    /// このフォルダが、パッケージか従来のメニューのどちらかで登録されているかを返す。
    /// </summary>
    /// <returns>登録されていれば <see langword="true"/>。</returns>
    public virtual bool IsRegistered() =>
        IsPackageRegistered() || _classic.IsRegistered();

    /// <summary>
    /// 項目が最初のメニューには出ず、「その他のオプションを確認」の中だけに出るかを返す。
    /// </summary>
    /// <returns>
    /// 従来のメニューだけに登録していれば <see langword="true"/>。開発者モードでないときと、外している途中のパッケージは数えない。
    /// </returns>
    public virtual bool IsClassicOnly() =>
        _classic.IsRegistered() && (IsRemovingOwnPackage || !_deployment.IsDeveloperMode() || !IsPackageRegistered());

    /// <summary>
    /// このフォルダのパッケージが登録されているかを返す。
    /// </summary>
    /// <returns>登録されていれば <see langword="true"/>。</returns>
    private bool IsPackageRegistered() => _deployment.Find().Any(IsThisDirectory);

    /// <summary>
    /// このフォルダをパッケージとして登録する。開発者モードでないときと、Windows に断られたときは、従来のメニューに登録する。
    /// ほかのフォルダのものが登録されていれば外す。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>登録の完了。</returns>
    public virtual async Task RegisterAsync(CancellationToken cancellationToken)
    {
        var usesPackage = _deployment.IsDeveloperMode();

        // 前の切り替えで、パッケージの登録までは済んでいることがある。戻らなかった処理を、もう一度行わない
        if (FinishRegistration())
            return;

        // どこで止まっても項目が消えないよう、確実に出せる従来の登録を先に用意する
        _classic.Register();
        foreach (var package in _deployment.Find().Where(package => !usesPackage || !IsThisDirectory(package)))
            await TryRemoveAsync(package, cancellationToken);

        // この版で断られていれば、従来の登録のまま使う。上で外す処理だけを、起動するたびに試す
        if (!usesPackage || (_classic.IsRefused(ReadManifestVersion()) && !IsPackageRegistered()))
            return;

        try
        {
            await _deployment.RegisterAsync(Directory, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !IsPackageRegistered())
        {
            // 組織の方針などで断られたら、従来のメニューに出す。同じ版では、起動するたびに試し直さない
            _logger.LogWarning(ex, "パッケージを登録できなかったので、従来の右クリックメニューに項目を出します。");
            _classic.SetRefusedVersion(ReadManifestVersion());
            return;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 前の版の登録が残っていて項目は出るので、二重に出ないよう、下で従来の登録を外す
            _logger.LogWarning(ex, "パッケージを登録し直せなかったので、前の版の登録のまま使います。");
        }

        // 前の切り替えの、パッケージを外す処理がまだ終わっていなければ、従来の登録を残す。残りは次の起動で行う
        if (IsRemovingOwnPackage)
            return;

        // パッケージの項目は従来のメニューにも出るので、ほかのフォルダの登録も外して、二重に出ないようにする
        _classic.Remove();
    }

    /// <summary>
    /// Windows の処理が戻らないときに、今の登録の状態で切り替えを終える。登録そのものは済んでいることがある。
    /// </summary>
    /// <returns>項目を出せる登録があれば <see langword="true"/>。残りの切り替えは、次の起動で行う。</returns>
    public virtual bool SettleRegistration() => FinishRegistration() || IsRegistered();

    /// <summary>
    /// このフォルダの今の版のパッケージが登録済みなら、残っている従来の登録を外して、切り替えを終える。
    /// 開発者モードでないときと、パッケージを外している途中なら、パッケージはこれから消えるので、従来の登録を残す。
    /// </summary>
    /// <returns>登録済みで、切り替えを終えたら <see langword="true"/>。</returns>
    private bool FinishRegistration()
    {
        if (IsRemovingOwnPackage || !_deployment.IsDeveloperMode())
            return false;

        var version = ReadManifestVersion();
        if (!_deployment.Find().Any(package => IsThisDirectory(package) && package.Version == version))
            return false;

        _classic.Remove();
        return true;
    }

    /// <summary>
    /// パッケージの登録を外す。外せなくても項目は出せるので、ログに残して先へ進む。
    /// </summary>
    /// <param name="package">外すパッケージ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>外し終えるか、あきらめたら完了するタスク。</returns>
    private async Task TryRemoveAsync(RegisteredPackage package, CancellationToken cancellationToken)
    {
        var isOwn = IsThisDirectory(package);
        if (isOwn)
            Interlocked.Increment(ref _ownRemovals);
        try
        {
            await _deployment.RemoveAsync(package.FullName, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "前に登録したパッケージを外せませんでした。{Package}", package.FullName);
        }
        finally
        {
            if (isOwn)
                Interlocked.Decrement(ref _ownRemovals);
        }
    }

    /// <summary>
    /// このフォルダの登録と、置き場所のフォルダが無くなった登録を外す。ほかのフォルダの本体の登録は残す。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ほかのフォルダの登録が残っていれば <see langword="true"/>。</returns>
    public virtual async Task<bool> UnregisterAsync(CancellationToken cancellationToken)
    {
        // 片方を外せなくても、もう片方は外す
        ExceptionDispatchInfo? failure = null;
        try
        {
            _classic.Unregister();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            failure = ExceptionDispatchInfo.Capture(ex);
        }

        var othersRemain = false;
        foreach (var package in _deployment.Find())
        {
            if (IsThisDirectory(package) || package.IsDirectoryGone)
                await _deployment.RemoveAsync(package.FullName, cancellationToken);
            else
                othersRemain = true;
        }

        failure?.Throw();
        return othersRemain || _classic.IsRegisteredElsewhere();
    }

    /// <summary>
    /// 登録し直す必要があるかを返す。
    /// </summary>
    /// <returns>
    /// 次のどれかなら <see langword="true"/>。このフォルダを前の版のまま登録している。登録してあるフォルダがもう無い。
    /// 切り替えが途中で止まり、パッケージと従来の登録が両方ある。
    /// パッケージで登録した後で、開発者モードがオフになった。従来の登録の後で開発者モードになり、最初のメニューに出せるようになった。
    /// 登録していないときと、まだあるほかのフォルダを登録しているときは <see langword="false"/>。
    /// </returns>
    public virtual bool IsOutdated()
    {
        var packages = _deployment.Find();
        if (_classic.IsRegistered())
            return packages.Count > 0 || (_deployment.IsDeveloperMode() && !_classic.IsRefused(ReadManifestVersion()));

        if (packages.FirstOrDefault(IsThisDirectory) is { } own)
            return !_deployment.IsDeveloperMode() || own.Version != ReadManifestVersion();

        if (_classic.IsRegisteredElsewhere())
            return false;

        return packages.Count > 0 ? packages.All(package => package.IsDirectoryGone) : _classic.IsOrphaned();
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
    /// パッケージの置き場所が、このフォルダかを調べる。
    /// </summary>
    /// <param name="package">パッケージ。</param>
    /// <returns>このフォルダなら <see langword="true"/>。</returns>
    private bool IsThisDirectory(RegisteredPackage package) =>
        string.Equals(package.Directory, Directory, StringComparison.OrdinalIgnoreCase);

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
}
