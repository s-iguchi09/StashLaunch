using StashLaunch.Features.AppIndexing;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索の候補 1 件。名前は比べやすい形にそろえてある。
/// </summary>
/// <param name="Entry">索引の 1 件。</param>
/// <param name="NormalizedName">そろえた名前。</param>
/// <param name="IsStashed">Stash に登録しているかどうか。</param>
/// <param name="LaunchCount">起動した回数。</param>
public sealed record SearchCandidate(IndexEntry Entry, string NormalizedName, bool IsStashed, int LaunchCount);

/// <summary>
/// 検索の候補の一覧。窓を出して最初に文字を打ったときに作り、窓を隠すまで使う。
/// </summary>
/// <param name="Candidates">候補の一覧。</param>
/// <param name="IsComplete">データベースも読めたかどうか。読めなかった候補は、その検索にだけ使い、残さない。</param>
public sealed record SearchContext(IReadOnlyList<SearchCandidate> Candidates, bool IsComplete = true);

/// <summary>
/// 検索の結果 1 件。
/// </summary>
/// <param name="Entry">索引の 1 件。</param>
/// <param name="IsStashed">Stash に登録しているかどうか。</param>
/// <param name="Score">点数。</param>
public sealed record SearchResult(IndexEntry Entry, bool IsStashed, int Score);
