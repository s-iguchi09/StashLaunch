using System.Text;

namespace StashLaunch.Features.InstantSearch;

/// <summary>
/// 検索の文字列と名前を比べて、どれだけ合うかの点数を付ける。
/// </summary>
/// <remarks>
/// 比べる前に、全角と半角、大文字と小文字、カタカナとひらがなをそろえる。日本語の名前を 1〜2 文字で探せるよう、部分一致も拾う。
/// </remarks>
public static class SearchScorer
{
    /// <summary>名前と同じとき。</summary>
    public const int ExactScore = 1000;

    /// <summary>名前の先頭と合うとき。</summary>
    public const int PrefixScore = 800;

    /// <summary>名前の中の単語の先頭と合うとき。</summary>
    public const int WordPrefixScore = 600;

    /// <summary>名前の途中と合うとき。</summary>
    public const int ContainsScore = 400;

    /// <summary>文字が順に含まれるとき(あいまい一致)。</summary>
    public const int SubsequenceScore = 100;

    /// <summary>単語の区切りとみなす文字。</summary>
    private const string Separators = " -_.()[]・　/\\";

    /// <summary>
    /// 比べられるよう、文字をそろえる。全角の英数字は半角に、大文字は小文字に、カタカナはひらがなにする。
    /// </summary>
    /// <param name="text">文字列。</param>
    /// <returns>そろえた文字列。</returns>
    public static string Normalize(string text)
    {
        // NTFS は、対になっていないサロゲートを含む名前を許す。そのままでは Normalize が例外を投げ、検索全体が失敗するので置き換える
        if (text.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF'))
            text = Encoding.Unicode.GetString(Encoding.Unicode.GetBytes(text));

        var normalized = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var builder = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
            builder.Append(c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c);
        return builder.ToString().Trim();
    }

    /// <summary>
    /// そろえた検索の文字列と、そろえた名前を比べて点数を付ける。
    /// </summary>
    /// <param name="query">そろえた検索の文字列。</param>
    /// <param name="name">そろえた名前。</param>
    /// <returns>点数。合わなければ 0。</returns>
    public static int Score(string query, string name)
    {
        if (query.Length == 0 || name.Length == 0)
            return 0;
        if (name == query)
            return ExactScore;
        if (name.StartsWith(query, StringComparison.Ordinal))
            return PrefixScore - Math.Min(name.Length - query.Length, 100);

        var index = name.IndexOf(query, StringComparison.Ordinal);
        if (index > 0)
        {
            // 単語の先頭で合うものを、途中で合うものより上にする
            for (var i = index; i >= 0; i = i + 1 < name.Length ? name.IndexOf(query, i + 1, StringComparison.Ordinal) : -1)
            {
                if (Separators.Contains(name[i - 1]))
                    return WordPrefixScore - Math.Min(i, 100);
            }

            return ContainsScore - Math.Min(index, 100);
        }

        return ScoreSubsequence(query, name);
    }

    /// <summary>
    /// 検索の文字が、名前の中に順に含まれるかを見る。間が空くほど点数を下げる。
    /// </summary>
    /// <param name="query">そろえた検索の文字列。</param>
    /// <param name="name">そろえた名前。</param>
    /// <returns>点数。含まれなければ 0。</returns>
    private static int ScoreSubsequence(string query, string name)
    {
        // 1 文字では、どこかに含まれるかだけになり、拾いすぎるので使わない
        if (query.Length < 2)
            return 0;

        var position = 0;
        var gaps = 0;
        foreach (var c in query)
        {
            var found = name.IndexOf(c, position);
            if (found < 0)
                return 0;
            gaps += found - position;
            position = found + 1;
        }

        return Math.Max(SubsequenceScore - gaps, 1);
    }
}
