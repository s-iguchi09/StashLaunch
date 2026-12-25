using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace StashLaunch.Features.Updating;

/// <summary>
/// Velopack を使って、GitHub Releases から新しい版を探し、取得する。
/// </summary>
public sealed class VelopackAppUpdater : IAppUpdater
{
    /// <summary>動作確認のときに、更新の取得元のフォルダを指定する環境変数の名前。</summary>
    private const string SourceVariable = "STASHLAUNCH_UPDATE_SOURCE";

    /// <summary>更新を公開しているリポジトリ。</summary>
    private const string RepositoryUrl = "https://github.com/s-iguchi09/StashLaunch";

    /// <summary>Velopack の更新の管理。初めて使うときに作る。</summary>
    private readonly Lazy<UpdateManager> _manager = new(CreateManager);

    /// <summary>今の版(3桁)。インストーラーで入れたものでなければ <see langword="null"/>。</summary>
    public Version? CurrentVersion =>
        _manager.Value is { IsInstalled: true, CurrentVersion: { } version } ? ToVersion(version) : null;

    /// <summary>
    /// 今の版より新しい版を探す。
    /// </summary>
    /// <returns>見つかった版。無ければ <see langword="null"/>。</returns>
    public async Task<AvailableUpdate?> FindAsync() =>
        await _manager.Value.CheckForUpdatesAsync().ConfigureAwait(false) is { } update
            ? new(ToVersion(update.TargetFullRelease.Version), update)
            : null;

    /// <summary>
    /// 新しい版を取得する。取得した版は、次に起動したときに Velopack が入れ替える。
    /// </summary>
    /// <param name="update">取得する版。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>取得し終えたら完了するタスク。</returns>
    public Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken) =>
        _manager.Value.DownloadUpdatesAsync(
            update.Package ?? throw new ArgumentException("取得に使う情報がありません。", nameof(update)),
            cancelToken: cancellationToken);

    /// <summary>
    /// 取得しておいた版に、このアプリが終了してから入れ替え、起動し直すよう頼む。呼んだ後に、60 秒以内にアプリを終了する。
    /// </summary>
    /// <param name="update">入れ替える版。</param>
    public void ApplyAfterExit(AvailableUpdate update) =>
        _manager.Value.WaitExitThenApplyUpdates(
            update.Package?.TargetFullRelease ?? throw new ArgumentException("入れ替えに使う情報がありません。", nameof(update)),
            silent: false,
            restart: true);

    /// <summary>
    /// 取得しておいた版を消し、次に起動しても入れ替わらないようにする。取得していなければ何もしない。
    /// </summary>
    /// <param name="update">消す版。</param>
    public void Discard(AvailableUpdate update)
    {
        // 起動したときに入れ替わるのは、このフォルダにある一番新しい版
        if (update.Package is { } package && VelopackLocator.Current.PackagesDir is { } directory)
            System.IO.File.Delete(System.IO.Path.Combine(directory, package.TargetFullRelease.FileName));
    }

    /// <summary>
    /// 取得元を決めて、更新の管理を作る。
    /// </summary>
    /// <returns>更新の管理。</returns>
    private static UpdateManager CreateManager() =>
        Environment.GetEnvironmentVariable(SourceVariable) is { Length: > 0 } folder
            ? new(new SimpleFileSource(new System.IO.DirectoryInfo(folder)))
            : new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));

    /// <summary>
    /// Velopack の版を、3桁の版にする。
    /// </summary>
    /// <param name="version">Velopack の版。</param>
    /// <returns>3桁の版。</returns>
    private static Version ToVersion(SemanticVersion version) => new(version.Major, version.Minor, version.Patch);
}
