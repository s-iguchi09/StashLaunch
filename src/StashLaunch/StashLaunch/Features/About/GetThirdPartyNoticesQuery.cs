using StashLaunch.Shared.Mediator;
using System.IO;

namespace StashLaunch.Features.About;

/// <summary>
/// StashLaunch 自身と、使っているライブラリのライセンスを読む要求。
/// </summary>
public sealed record GetThirdPartyNoticesQuery : IQuery<string>;

/// <summary>
/// <see cref="GetThirdPartyNoticesQuery"/> を処理する。
/// </summary>
public sealed class GetThirdPartyNoticesQueryHandler : IQueryHandler<GetThirdPartyNoticesQuery, string>
{
    /// <summary>StashLaunch 自身のライセンスの、本体に埋め込んだファイルの名前。</summary>
    private const string OwnResourceName = "LICENSE.txt";

    /// <summary>使っているライブラリのライセンスの、本体に埋め込んだファイルの名前。</summary>
    private const string ThirdPartyResourceName = "ThirdPartyNotices.txt";

    /// <summary>
    /// 本体に埋め込んだファイルを読み、StashLaunch 自身のもの、ライブラリのものの順につなげる。
    /// </summary>
    /// <param name="query">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ライセンスの全文。</returns>
    public async ValueTask<string> HandleAsync(GetThirdPartyNoticesQuery query, CancellationToken cancellationToken)
    {
        var own = await ReadAsync(OwnResourceName, cancellationToken);
        var thirdParty = await ReadAsync(ThirdPartyResourceName, cancellationToken);
        return $"StashLaunch のライセンス{Environment.NewLine}{Environment.NewLine}{own.TrimEnd()}{Environment.NewLine}{Environment.NewLine}{thirdParty}";
    }

    /// <summary>
    /// 本体に埋め込んだファイルを1つ読む。
    /// </summary>
    /// <param name="name">ファイルの名前。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>ファイルの全文。</returns>
    private static async Task<string> ReadAsync(string name, CancellationToken cancellationToken)
    {
        await using var stream = typeof(GetThirdPartyNoticesQueryHandler).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} が本体に埋め込まれていません。");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
