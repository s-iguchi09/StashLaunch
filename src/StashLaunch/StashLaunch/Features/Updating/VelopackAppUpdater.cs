using StashLaunch.Shared.Interop;
using Velopack;
using Velopack.Sources;

namespace StashLaunch.Features.Updating;

/// <summary>
/// Velopack を使って、GitHub Releases から新しい版を探し、ダウンロードする。
/// </summary>
public sealed class VelopackAppUpdater : IAppUpdater
{
    /// <summary>動作確認のときに、更新を探す先のフォルダを指定する環境変数の名前。</summary>
    private const string SourceVariable = "STASHLAUNCH_UPDATE_SOURCE";

    /// <summary>更新を公開しているリポジトリ。</summary>
    private const string RepositoryUrl = "https://github.com/s-iguchi09/StashLaunch";

    /// <summary>Velopack の更新の管理。初めて使うときに作る。</summary>
    private readonly Lazy<UpdateManager> _manager = new(CreateManager);

    /// <summary>
    /// 今の版(3桁)。インストーラーで入れたものでなければ <see langword="null"/>。
    /// Windows のパッケージの環境の中で動いているときは、データの置き場所が振り替えられることがあるので、更新しないよう <see langword="null"/> にする。
    /// </summary>
    public Version? CurrentVersion =>
        !Kernel32.HasPackageIdentity() && _manager.Value is { IsInstalled: true, CurrentVersion: { } version } ? ToVersion(version) : null;

    /// <summary>
    /// 今の版より新しい版を探す。
    /// </summary>
    /// <returns>見つかった版。なければ <see langword="null"/>。</returns>
    public async Task<AvailableUpdate?> FindAsync() =>
        await _manager.Value.CheckForUpdatesAsync().ConfigureAwait(false) is { } update
            ? new(ToVersion(update.TargetFullRelease.Version), update)
            : null;

    /// <summary>
    /// 新しい版をダウンロードする。ダウンロードした版は、入れ替えてよければ、次に起動したときに Velopack が入れ替える。
    /// </summary>
    /// <param name="update">ダウンロードする版。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ダウンロードし終えたら完了するタスク。</returns>
    public Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken) =>
        _manager.Value.DownloadUpdatesAsync(
            update.Package ?? throw new ArgumentException("ダウンロードに使う情報がありません。", nameof(update)),
            cancelToken: cancellationToken);

    /// <summary>
    /// ダウンロードしておいた版に、このアプリが終了してから入れ替え、起動し直すよう頼む。呼んだ後に、60秒以内にアプリを終了する。
    /// </summary>
    /// <param name="update">入れ替える版。</param>
    public void ApplyAfterExit(AvailableUpdate update) =>
        _manager.Value.WaitExitThenApplyUpdates(
            update.Package?.TargetFullRelease ?? throw new ArgumentException("入れ替えに使う情報がありません。", nameof(update)),
            silent: false,
            restart: true);

    /// <summary>
    /// 探す先を決めて、更新の管理を作る。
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
    /// <returns>3桁の版。元が <see langword="null"/> なら <see langword="null"/>。</returns>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(version))]
    internal static Version? ToVersion(SemanticVersion? version) =>
        version is null ? null : new(version.Major, version.Minor, version.Patch);
}
