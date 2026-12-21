namespace StashLaunch.Shared.Mediator;

/// <summary>
/// 要求を、対応するハンドラーへ届ける窓口。
/// </summary>
public interface IMediator
{
    /// <summary>
    /// 状態を変える要求を送る。
    /// </summary>
    /// <typeparam name="TResult">処理結果の型。</typeparam>
    /// <param name="command">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理結果。</returns>
    ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default);

    /// <summary>
    /// 値を取得する要求を送る。
    /// </summary>
    /// <typeparam name="TResult">取得する値の型。</typeparam>
    /// <param name="query">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>取得した値。</returns>
    ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default);
}
