namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// Windows に登録されているパッケージ。
/// </summary>
/// <param name="FullName">パッケージの完全な名前。</param>
/// <param name="Directory">置き場所のフォルダ。わからなければ <see langword="null"/>。</param>
/// <param name="IsDirectoryGone">置き場所のフォルダが、無くなったとはっきりわかるかどうか。</param>
/// <param name="Version">登録されている版(4桁)。</param>
public sealed record RegisteredPackage(string FullName, string? Directory, bool IsDirectoryGone, Version Version);

/// <summary>
/// 右クリックメニューのパッケージを、Windows に登録したり外したりするもの。
/// </summary>
public interface IPackageDeployment
{
    /// <summary>
    /// 署名の無いパッケージを登録できる、開発者モードかどうかを調べる。
    /// </summary>
    /// <returns>開発者モードなら <see langword="true"/>。</returns>
    bool IsDeveloperMode();

    /// <summary>
    /// 今のユーザーに登録されている、このアプリのパッケージを探す。
    /// </summary>
    /// <returns>見つかったパッケージ。</returns>
    IReadOnlyList<RegisteredPackage> Find();

    /// <summary>
    /// フォルダをパッケージとして登録する。
    /// </summary>
    /// <param name="directory">マニフェストのあるフォルダ。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>登録し終えたら完了するタスク。</returns>
    Task RegisterAsync(string directory, CancellationToken cancellationToken);

    /// <summary>
    /// 登録を外す。
    /// </summary>
    /// <param name="fullName">外すパッケージの完全な名前。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>外し終えたら完了するタスク。</returns>
    Task RemoveAsync(string fullName, CancellationToken cancellationToken);
}
