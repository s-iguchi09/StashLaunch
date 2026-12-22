using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューの状態。
/// </summary>
public enum ContextMenuState
{
    /// <summary>パッケージに要るファイルが欠けていて、登録できない。</summary>
    Unavailable,

    /// <summary>登録していない。</summary>
    Disabled,

    /// <summary>登録している。</summary>
    Enabled,
}

/// <summary>
/// 右クリックメニューの状態を調べる要求。
/// </summary>
public sealed record GetContextMenuStateQuery : IQuery<ContextMenuState>;

/// <summary>
/// <see cref="GetContextMenuStateQuery"/> を処理する。
/// </summary>
/// <param name="package">右クリックメニューのパッケージ。</param>
public sealed class GetContextMenuStateQueryHandler(ContextMenuPackage package) : IQueryHandler<GetContextMenuStateQuery, ContextMenuState>
{
    /// <summary>
    /// 右クリックメニューの状態を調べる。パッケージの一覧を読むので、別のスレッドで行う。
    /// </summary>
    /// <returns>右クリックメニューの状態。</returns>
    public ValueTask<ContextMenuState> HandleAsync(GetContextMenuStateQuery query, CancellationToken cancellationToken) =>
        new(Task.Run(
            () => package.IsRegistered() && !package.IsHidden()
                ? ContextMenuState.Enabled
                : package.FindMissingFiles().Count > 0 ? ContextMenuState.Unavailable : ContextMenuState.Disabled,
            cancellationToken));
}
