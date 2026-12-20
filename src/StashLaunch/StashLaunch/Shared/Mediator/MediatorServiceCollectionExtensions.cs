using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace StashLaunch.Shared.Mediator;

/// <summary>
/// <see cref="IMediator"/> を DI コンテナへ登録する拡張メソッド。
/// </summary>
public static class MediatorServiceCollectionExtensions
{
    /// <summary>
    /// <see cref="IMediator"/> と、アセンブリ内のすべてのハンドラーを登録する。
    /// </summary>
    /// <param name="services">登録先。</param>
    /// <param name="assembly">ハンドラーを探すアセンブリ。</param>
    /// <returns>登録先。</returns>
    public static IServiceCollection AddMediator(this IServiceCollection services, Assembly assembly)
    {
        services.AddSingleton<IMediator, InProcessMediator>();

        foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
        {
            foreach (var handler in type.GetInterfaces().Where(IsHandlerInterface))
                services.AddTransient(handler, type);
        }

        return services;
    }

    /// <summary>
    /// ハンドラーのインターフェイスかどうかを判定する。
    /// </summary>
    /// <param name="type">判定する型。</param>
    /// <returns>ハンドラーのインターフェイスなら <see langword="true"/>。</returns>
    private static bool IsHandlerInterface(Type type) =>
        type.IsGenericType
        && (type.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
            || type.GetGenericTypeDefinition() == typeof(IQueryHandler<,>));
}
