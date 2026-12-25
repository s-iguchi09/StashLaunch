using StashLaunch.Features.ContextMenu;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// パッケージの登録の偽物。Windows には登録しない。
/// </summary>
internal sealed class FakeDeployment : IPackageDeployment
{
    /// <summary>登録されているパッケージ。</summary>
    public List<RegisteredPackage> Packages { get; } = [];

    /// <summary>開発者モードかどうか。</summary>
    public bool DeveloperMode { get; set; }

    /// <summary>登録と解除の前に行うこと。例外を出すと、その処理は失敗する。</summary>
    public Action? BeforeChange { get; set; }

    /// <summary>登録を済ませた後、処理を戻さないかどうか。</summary>
    public bool HangsAfterRegister { get; set; }

    /// <summary>登録を外す前に待つもの。</summary>
    public Task BeforeRemove { get; set; } = Task.CompletedTask;

    /// <summary>登録しようとした回数。</summary>
    public int RegisterCount { get; private set; }

    /// <summary>
    /// 開発者モードかどうかを返す。
    /// </summary>
    /// <returns>開発者モードなら <see langword="true"/>。</returns>
    public bool IsDeveloperMode() => DeveloperMode;

    /// <summary>
    /// 登録されているパッケージを返す。
    /// </summary>
    /// <returns>パッケージの写し。</returns>
    public IReadOnlyList<RegisteredPackage> Find() => [.. Packages];

    /// <summary>
    /// 登録したことにする。
    /// </summary>
    /// <param name="directory">フォルダ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>完了したタスク。戻さないときは終わらない。</returns>
    public Task RegisterAsync(string directory, CancellationToken cancellationToken)
    {
        RegisterCount++;
        BeforeChange?.Invoke();
        Packages.Clear();
        Packages.Add(new("own", directory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        return HangsAfterRegister ? Task.Delay(Timeout.Infinite, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>
    /// 登録を外したことにする。
    /// </summary>
    /// <param name="fullName">外すパッケージ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>外し終えたら完了するタスク。</returns>
    public async Task RemoveAsync(string fullName, CancellationToken cancellationToken)
    {
        BeforeChange?.Invoke();
        await BeforeRemove;
        Packages.RemoveAll(package => package.FullName == fullName);
    }
}
