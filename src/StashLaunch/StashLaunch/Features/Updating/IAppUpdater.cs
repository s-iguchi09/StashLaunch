using Velopack;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 見つかった新しい版。
/// </summary>
/// <param name="Version">版(3桁)。</param>
/// <param name="Package">ダウンロードするときに使う情報。</param>
public sealed record AvailableUpdate(Version Version, UpdateInfo? Package);

/// <summary>
/// 新しい版を探し、ダウンロードするもの。
/// </summary>
public interface IAppUpdater
{
    /// <summary>今の版(3桁)。インストーラーで入れたものでなければ <see langword="null"/>。</summary>
    Version? CurrentVersion { get; }

    /// <summary>
    /// 今の版より新しい版を探す。
    /// </summary>
    /// <returns>見つかった版。なければ <see langword="null"/>。</returns>
    Task<AvailableUpdate?> FindAsync();

    /// <summary>
    /// 新しい版をダウンロードする。修正だけの版と、利用者が選んだ版は、次に起動したときに入れ替わる。
    /// </summary>
    /// <param name="update">ダウンロードする版。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ダウンロードし終えたら完了するタスク。</returns>
    Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// ダウンロードしておいた版に、このアプリが終了してから入れ替え、起動し直すよう頼む。呼んだ後に、アプリを終了する。
    /// </summary>
    /// <param name="update">入れ替える版。</param>
    void ApplyAfterExit(AvailableUpdate update);
}
