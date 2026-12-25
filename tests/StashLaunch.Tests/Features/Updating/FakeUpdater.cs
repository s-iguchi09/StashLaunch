using StashLaunch.Features.Updating;

namespace StashLaunch.Tests.Features.Updating;

/// <summary>
/// 決めた版を返す、更新の偽物。
/// </summary>
internal sealed class FakeUpdater : IAppUpdater
{
    /// <summary>今の版。</summary>
    public Version? CurrentVersion { get; set; } = new(1, 2, 3);

    /// <summary>見つかる版。無ければ <see langword="null"/>。</summary>
    public Version? Next { get; set; }

    /// <summary>探している間に行うこと。</summary>
    public Action? OnFind { get; set; }

    /// <summary>探した結果の代わりに返すタスク。終わらない通信を試すのに使う。</summary>
    public Task<AvailableUpdate?>? Pending { get; set; }

    /// <summary>探した回数。</summary>
    public int FindCount { get; private set; }

    /// <summary>取得に失敗するときの例外。</summary>
    public Exception? DownloadFailure { get; set; }

    /// <summary>終了した後に入れ替えるよう頼まれた版。</summary>
    public Version? AppliedAfterExit { get; private set; }

    /// <summary>取得している間に行うこと。</summary>
    public Action? OnDownload { get; set; }

    /// <summary>取得した版。消すと <see langword="null"/> に戻る。</summary>
    public Version? Downloaded { get; private set; }

    /// <summary>
    /// 決めた版を返す。
    /// </summary>
    /// <returns>見つかった版。</returns>
    public Task<AvailableUpdate?> FindAsync()
    {
        FindCount++;
        OnFind?.Invoke();
        return Pending ?? Task.FromResult(Next is null ? null : new AvailableUpdate(Next, null));
    }

    /// <summary>
    /// 取得した版を覚える。
    /// </summary>
    /// <param name="update">取得する版。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>完了したタスク。</returns>
    public Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken)
    {
        if (DownloadFailure is { } failure)
            return Task.FromException(failure);
        OnDownload?.Invoke();
        Downloaded = update.Version;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 頼まれた版を覚える。
    /// </summary>
    /// <param name="update">入れ替える版。</param>
    public void ApplyAfterExit(AvailableUpdate update) => AppliedAfterExit = update.Version;

    /// <summary>
    /// 取得した版を消す。
    /// </summary>
    /// <param name="update">消す版。</param>
    public void Discard(AvailableUpdate update)
    {
        if (Downloaded == update.Version)
            Downloaded = null;
    }
}
