using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Mediator;
using System.IO;
using System.Security;

namespace StashLaunch.Features.Startup;

/// <summary>
/// Windows の起動時に始める登録の状態。
/// </summary>
public enum StartupState
{
    /// <summary>登録していない。</summary>
    Disabled,

    /// <summary>登録している。</summary>
    Enabled,

    /// <summary>登録しているが、利用者が Windows の設定でオフにしている。</summary>
    Blocked,
}

/// <summary>
/// Windows の起動時に始める登録の状態を調べる要求。
/// </summary>
public sealed record GetStartupStateQuery : IQuery<StartupState>;

/// <summary>
/// <see cref="GetStartupStateQuery"/> を処理する。
/// </summary>
/// <param name="entry">登録。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class GetStartupStateQueryHandler(IStartupEntry entry, ILogger<GetStartupStateQueryHandler> logger)
    : IQueryHandler<GetStartupStateQuery, StartupState>
{
    /// <summary>
    /// 状態を調べる。読み取れなければ、登録していないものとして扱う。
    /// </summary>
    /// <returns>状態。</returns>
    public ValueTask<StartupState> HandleAsync(GetStartupStateQuery query, CancellationToken cancellationToken)
    {
        try
        {
            // 別のフォルダの本体を指す登録は、この本体を始めないので、登録していないものとして扱う
            if (!string.Equals(entry.Read(), SetStartupEnabledCommandHandler.CommandLine, StringComparison.OrdinalIgnoreCase))
                return new(StartupState.Disabled);

            return new(entry.IsBlocked ? StartupState.Blocked : StartupState.Enabled);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            logger.LogWarning(ex, "Windows の起動時に始める登録を読み取れませんでした。");
            return new(StartupState.Disabled);
        }
    }
}
