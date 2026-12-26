using StashLaunch.Features.InstantSearch;

namespace StashLaunch.Tests.Features.InstantSearch;

/// <summary>
/// 検索の点数の付け方のテスト。
/// </summary>
public class SearchScorerTests
{
    /// <summary>対になっていないサロゲートを含む名前(NTFS では作れる)でも、例外を出さずにそろえる。</summary>
    [Fact]
    public void Normalize_不正な文字があっても例外を出さない() =>
        SearchScorer.Normalize("A\uD800B").Should().Be("a\uFFFDb");

    /// <summary>全角と半角、大文字と小文字、カタカナとひらがなをそろえる。</summary>
    [Theory]
    [InlineData("ＷＯＲＤ", "word")]
    [InlineData("メモ帳", "めも帳")]
    [InlineData("ｶﾞｲﾄﾞ", "がいど")]
    public void Normalize_文字をそろえる(string text, string expected)
    {
        SearchScorer.Normalize(text).Should().Be(expected);
    }

    /// <summary>同じ、先頭、単語の先頭、途中、あいまいの順に点数が高い。</summary>
    [Fact]
    public void Score_合い方の順に点数が高い()
    {
        var exact = SearchScorer.Score("code", "code");
        var prefix = SearchScorer.Score("code", "codex");
        var word = SearchScorer.Score("code", "visual studio code");
        var contains = SearchScorer.Score("code", "unicode");
        var fuzzy = SearchScorer.Score("vsc", "visual studio code");

        exact.Should().BeGreaterThan(prefix);
        prefix.Should().BeGreaterThan(word);
        word.Should().BeGreaterThan(contains);
        contains.Should().BeGreaterThan(fuzzy);
        fuzzy.Should().BePositive();
    }

    /// <summary>日本語の名前を、1〜2 文字の途中の一致でも拾う。</summary>
    [Theory]
    [InlineData("帳", "めも帳")]
    [InlineData("電卓", "電卓")]
    [InlineData("めも", "めも帳")]
    [InlineData("設定", "windows の設定")]
    public void Score_日本語を短い文字で拾う(string query, string name)
    {
        SearchScorer.Score(SearchScorer.Normalize(query), SearchScorer.Normalize(name)).Should().BePositive();
    }

    /// <summary>1 文字では、あいまい一致は使わない。</summary>
    [Fact]
    public void Score_一文字はあいまい一致を使わない()
    {
        SearchScorer.Score("z", "abc").Should().Be(0);
        SearchScorer.Score("ac", "abc").Should().BePositive();
    }
}
