using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;

namespace StashLaunch.Shared.Mediator;

/// <summary>
/// DI コンテナからハンドラーを探し、同じスレッドでそのまま呼び出す <see cref="IMediator"/>。
/// </summary>
/// <param name="services">ハンドラーを登録した DI コンテナ。</param>
public sealed class InProcessMediator(IServiceProvider services) : IMediator
{
    /// <summary>要求の型ごとに作った呼び出し役。2回目からはリフレクションを使わずに済む。</summary>
    private readonly ConcurrentDictionary<Type, object> _invokers = new();

    /// <summary>
    /// 変更の要求を、対応するハンドラーへ送る。
    /// </summary>
    public ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return GetInvoker<TResult>(typeof(CommandInvoker<,>), command.GetType()).InvokeAsync(services, command, cancellationToken);
    }

    /// <summary>
    /// 読み取りの要求を、対応するハンドラーへ送る。
    /// </summary>
    public ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return GetInvoker<TResult>(typeof(QueryInvoker<,>), query.GetType()).InvokeAsync(services, query, cancellationToken);
    }

    /// <summary>
    /// 要求の型に合う呼び出し役を取り出す。無ければ作る。
    /// </summary>
    /// <typeparam name="TResult">処理結果の型。</typeparam>
    /// <param name="openInvokerType">呼び出し役の型(型引数を埋める前)。</param>
    /// <param name="requestType">要求の型。</param>
    /// <returns>呼び出し役。</returns>
    private Invoker<TResult> GetInvoker<TResult>(Type openInvokerType, Type requestType) =>
        (Invoker<TResult>)_invokers.GetOrAdd(
            requestType,
            static (type, open) => Activator.CreateInstance(open.MakeGenericType(type, typeof(TResult)))!,
            openInvokerType);

    /// <summary>
    /// 要求の具体的な型を知っている呼び出し役の共通部分。
    /// </summary>
    /// <typeparam name="TResult">処理結果の型。</typeparam>
    private abstract class Invoker<TResult>
    {
        /// <summary>
        /// ハンドラーを探して呼び出す。
        /// </summary>
        /// <param name="services">ハンドラーを登録した DI コンテナ。</param>
        /// <param name="request">要求。</param>
        /// <param name="cancellationToken">中断の通知。</param>
        /// <returns>処理結果。</returns>
        public abstract ValueTask<TResult> InvokeAsync(IServiceProvider services, object request, CancellationToken cancellationToken);
    }

    /// <summary>
    /// <see cref="ICommandHandler{TCommand, TResult}"/> の呼び出し役。
    /// </summary>
    /// <typeparam name="TCommand">要求の型。</typeparam>
    /// <typeparam name="TResult">処理結果の型。</typeparam>
    private sealed class CommandInvoker<TCommand, TResult> : Invoker<TResult>
        where TCommand : ICommand<TResult>
    {
        /// <summary>
        /// 変更の要求のハンドラーを取り出して呼ぶ。
        /// </summary>
        public override ValueTask<TResult> InvokeAsync(IServiceProvider services, object request, CancellationToken cancellationToken) =>
            services.GetRequiredService<ICommandHandler<TCommand, TResult>>().HandleAsync((TCommand)request, cancellationToken);
    }

    /// <summary>
    /// <see cref="IQueryHandler{TQuery, TResult}"/> の呼び出し役。
    /// </summary>
    /// <typeparam name="TQuery">要求の型。</typeparam>
    /// <typeparam name="TResult">取得する値の型。</typeparam>
    private sealed class QueryInvoker<TQuery, TResult> : Invoker<TResult>
        where TQuery : IQuery<TResult>
    {
        /// <summary>
        /// 読み取りの要求のハンドラーを取り出して呼ぶ。
        /// </summary>
        public override ValueTask<TResult> InvokeAsync(IServiceProvider services, object request, CancellationToken cancellationToken) =>
            services.GetRequiredService<IQueryHandler<TQuery, TResult>>().HandleAsync((TQuery)request, cancellationToken);
    }
}
