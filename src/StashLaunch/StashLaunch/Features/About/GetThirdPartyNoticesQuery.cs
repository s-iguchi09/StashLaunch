using StashLaunch.Shared.Mediator;
using System.IO;

namespace StashLaunch.Features.About;

/// <summary>
/// 使っているライブラリのライセンスを読む要求。
/// </summary>
public sealed record GetThirdPartyNoticesQuery : IQuery<string>;

/// <summary>
/// <see cref="GetThirdPartyNoticesQuery"/> を処理する。
/// </summary>
public sealed class GetThirdPartyNoticesQueryHandler : IQueryHandler<GetThirdPartyNoticesQuery, string>
{
    /// <summary>本体に埋め込んだファイルの名前。</summary>
    private const string ResourceName = "ThirdPartyNotices.txt";

    /// <summary>
    /// 本体に埋め込んだファイルを読む。
    /// </summary>
    /// <param name="query">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ライセンスの全文。</returns>
    public async ValueTask<string> HandleAsync(GetThirdPartyNoticesQuery query, CancellationToken cancellationToken)
    {
        await using var stream = typeof(GetThirdPartyNoticesQueryHandler).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} が本体に埋め込まれていません。");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
