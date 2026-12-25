using Velopack;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 見つかった新しい版。
/// </summary>
/// <param name="Version">版(3桁)。</param>
/// <param name="Package">取得するときに使う情報。</param>
public sealed record AvailableUpdate(Version Version, UpdateInfo? Package);

/// <summary>
/// 新しい版を探し、取得するもの。
/// </summary>
public interface IAppUpdater
{
    /// <summary>今の版(3桁)。インストーラーで入れたものでなければ <see langword="null"/>。</summary>
    Version? CurrentVersion { get; }

    /// <summary>
    /// 今の版より新しい版を探す。
    /// </summary>
    /// <returns>見つかった版。無ければ <see langword="null"/>。</returns>
    Task<AvailableUpdate?> FindAsync();

    /// <summary>
    /// 新しい版を取得する。取得した版は、次に起動したときに入れ替わる。
    /// </summary>
    /// <param name="update">取得する版。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>取得し終えたら完了するタスク。</returns>
    Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// 取得しておいた版に、このアプリが終了してから入れ替え、起動し直すよう頼む。呼んだ後に、アプリを終了する。
    /// </summary>
    /// <param name="update">入れ替える版。</param>
    void ApplyAfterExit(AvailableUpdate update);

    /// <summary>
    /// 取得しておいた版を消し、次に起動しても入れ替わらないようにする。取得していなければ何もしない。
    /// </summary>
    /// <param name="update">消す版。</param>
    /// <exception cref="System.IO.IOException">消せなかったとき。</exception>
    /// <exception cref="UnauthorizedAccessException">消す権限が無いとき。</exception>
    void Discard(AvailableUpdate update);
}
