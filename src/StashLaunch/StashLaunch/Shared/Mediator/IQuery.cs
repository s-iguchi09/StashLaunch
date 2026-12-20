namespace StashLaunch.Shared.Mediator;

/// <summary>
/// 状態を変えずに値を取得する要求。
/// </summary>
/// <typeparam name="TResult">取得する値の型。</typeparam>
public interface IQuery<TResult>;

/// <summary>
/// <see cref="IQuery{TResult}"/> を処理するハンドラー。
/// </summary>
/// <typeparam name="TQuery">処理する要求の型。</typeparam>
/// <typeparam name="TResult">取得する値の型。</typeparam>
public interface IQueryHandler<in TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    /// <summary>
    /// 要求を処理する。
    /// </summary>
    /// <param name="query">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>取得した値。</returns>
    ValueTask<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken);
}
