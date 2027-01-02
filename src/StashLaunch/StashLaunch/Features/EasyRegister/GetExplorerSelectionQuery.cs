using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.EasyRegister;

/// <summary>
/// エクスプローラーのウィンドウやデスクトップで選んでいる、ファイルとフォルダのパスを調べる要求。
/// </summary>
/// <param name="Window">調べるウィンドウ。</param>
public sealed record GetExplorerSelectionQuery(nint Window) : IQuery<IReadOnlyList<string>>;

/// <summary>
/// <see cref="GetExplorerSelectionQuery"/> を処理する。
/// </summary>
/// <param name="reader">選択を読むもの。</param>
public sealed class GetExplorerSelectionQueryHandler(ExplorerSelectionReader reader)
    : IQueryHandler<GetExplorerSelectionQuery, IReadOnlyList<string>>
{
    /// <summary>
    /// 選んでいる項目のパスを調べる。
    /// </summary>
    /// <returns>パスの一覧。選んでいなければ空。</returns>
    public ValueTask<IReadOnlyList<string>> HandleAsync(GetExplorerSelectionQuery query, CancellationToken cancellationToken) =>
        new(reader.ReadAsync(query.Window));
}

/// <summary>
/// エクスプローラーの選択を、専用のスレッドで読む。
/// エクスプローラーが応えない間も、UI のスレッドやクリップボードの読み取りを止めないため、スレッドを分ける。
/// </summary>
public sealed class ExplorerSelectionReader : IDisposable
{
    /// <summary>選択を読むスレッド。</summary>
    private readonly StaWorker _worker = new("StashLaunch.ExplorerSelection");

    /// <summary>
    /// 選んでいる項目のパスを読む。
    /// </summary>
    /// <param name="window">調べるウィンドウ。</param>
    /// <returns>パスの一覧。</returns>
    public Task<IReadOnlyList<string>> ReadAsync(nint window) => _worker.RunAsync(() => ExplorerSelection.GetPaths(window));

    /// <summary>
    /// スレッドを止める。
    /// </summary>
    public void Dispose() => _worker.Dispose();
}
