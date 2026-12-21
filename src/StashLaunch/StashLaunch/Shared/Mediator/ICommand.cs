namespace StashLaunch.Shared.Mediator;

/// <summary>
/// 状態の変更や副作用を伴う要求。
/// </summary>
/// <typeparam name="TResult">処理結果の型。結果が無いときは <see cref="R3.Unit"/>。</typeparam>
public interface ICommand<TResult>;

/// <summary>
/// <see cref="ICommand{TResult}"/> を処理するハンドラー。
/// </summary>
/// <typeparam name="TCommand">処理する要求の型。</typeparam>
/// <typeparam name="TResult">処理結果の型。</typeparam>
public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    /// <summary>
    /// 要求を処理する。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理結果。</returns>
    ValueTask<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken);
}
