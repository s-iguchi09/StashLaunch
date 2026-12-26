using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 候補の一覧から、検索の文字列に合うものを点数の高い順に選ぶ要求。
/// </summary>
/// <param name="Context">候補の一覧。</param>
/// <param name="Text">検索の文字列。</param>
/// <param name="MaxResults">返す件数の上限。</param>
public sealed record SearchItemsQuery(SearchContext Context, string Text, int MaxResults) : IQuery<IReadOnlyList<SearchResult>>;

/// <summary>
/// <see cref="SearchItemsQuery"/> を処理する。
/// </summary>
public sealed class SearchItemsQueryHandler : IQueryHandler<SearchItemsQuery, IReadOnlyList<SearchResult>>
{
    /// <summary>起動した回数 1 回あたりに足す点数。</summary>
    public const int LaunchBonus = 10;

    /// <summary>起動した回数から足す点数の上限。</summary>
    public const int MaxLaunchBonus = 200;

    /// <summary>Stash に登録しているものに足す点数。</summary>
    public const int StashBonus = 50;

    /// <summary>
    /// 合うものを選ぶ。メモリの中だけで済むので、呼び出し元のスレッドで行う。
    /// </summary>
    /// <returns>点数の高い順の結果。</returns>
    public ValueTask<IReadOnlyList<SearchResult>> HandleAsync(SearchItemsQuery query, CancellationToken cancellationToken)
    {
        var text = SearchScorer.Normalize(query.Text);
        var results = new List<(SearchCandidate Candidate, int Score)>();
        foreach (var candidate in query.Context.Candidates)
        {
            var score = SearchScorer.Score(text, candidate.NormalizedName);
            if (score == 0)
                continue;

            // 合ったものの中で、よく使うものと登録したものを上にする
            score += Math.Min(candidate.LaunchCount, MaxLaunchBonus / LaunchBonus) * LaunchBonus;
            if (candidate.IsStashed)
                score += StashBonus;
            results.Add((candidate, score));
        }

        IReadOnlyList<SearchResult> top = results
            .OrderByDescending(result => result.Score)
            .ThenBy(result => result.Candidate.Entry.Name.Length)
            .ThenBy(result => result.Candidate.Entry.Name, StringComparer.CurrentCulture)
            .Take(query.MaxResults)
            .Select(result => new SearchResult(result.Candidate.Entry, result.Candidate.IsStashed, result.Score))
            .ToList();
        return new(top);
    }
}
