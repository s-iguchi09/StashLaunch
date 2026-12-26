using StashLaunch.Features.Updating;

namespace StashLaunch.Tests.Features.Updating;

/// <summary>
/// <see cref="UpdatePolicy"/> の、版の境目のテスト。
/// </summary>
public class UpdatePolicyTests
{
    /// <summary>修正だけの版か、選んだ版だけを、起動のときに入れ替える。</summary>
    [Theory]
    [InlineData("1.2.4", null, true)]
    [InlineData("1.3.0", null, false)]
    [InlineData("1.3.0", "1.3.0", true)]
    [InlineData("1.3.0", "1.3.1", false)]
    [InlineData("2.2.3", null, false)]
    [InlineData("2.0.0", "壊れた値", false)]
    public void CanApplyOnStartup_入れ替えてよい版(string downloaded, string? approved, bool expected) =>
        UpdatePolicy.CanApplyOnStartup(new(1, 2, 3), Version.Parse(downloaded), approved).Should().Be(expected);

    /// <summary>飛ばした版とそれより古い版は知らせず、新しい版は知らせる。読めない値なら知らせる。</summary>
    [Theory]
    [InlineData("1.2.9", "1.3.0", true)]
    [InlineData("1.3.0", "1.3.0", true)]
    [InlineData("1.3.1", "1.3.0", false)]
    [InlineData("1.10.0", "1.9.0", false)]
    [InlineData("1.3.0", null, false)]
    [InlineData("1.3.0", "", false)]
    [InlineData("1.3.0", "壊れた値", false)]
    public void IsSkipped_飛ばした版(string next, string? skipped, bool expected) =>
        UpdatePolicy.IsSkipped(Version.Parse(next), skipped).Should().Be(expected);
}
