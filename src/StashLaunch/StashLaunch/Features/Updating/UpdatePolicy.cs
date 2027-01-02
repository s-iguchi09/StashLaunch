namespace StashLaunch.Features.Updating;

/// <summary>
/// 新しい版を、利用者に選んでもらわずに入れてよいかの決まり。
/// </summary>
public static class UpdatePolicy
{
    /// <summary>
    /// 修正だけの版(1桁目と2桁目が同じ版)かを調べる。
    /// </summary>
    /// <param name="current">今の版。</param>
    /// <param name="next">新しい版。</param>
    /// <returns>修正だけの版なら <see langword="true"/>。</returns>
    public static bool IsFixOnly(Version current, Version next) =>
        next.Major == current.Major && next.Minor == current.Minor;

    /// <summary>
    /// ダウンロードしておいた版に、起動したときに入れ替えてよいかを調べる。
    /// </summary>
    /// <remarks>
    /// 飛ばした版や、入れ替えに失敗した版のファイルが残っていても、利用者が選んでいなければ入れ替えない。
    /// </remarks>
    /// <param name="current">今の版。</param>
    /// <param name="downloaded">ダウンロードしておいた版。</param>
    /// <param name="approved">利用者が、次の起動で更新することを選んだ版。</param>
    /// <returns>修正だけの版か、利用者が選んだ版なら <see langword="true"/>。</returns>
    public static bool CanApplyOnStartup(Version current, Version downloaded, string? approved) =>
        IsFixOnly(current, downloaded) || downloaded.ToString() == approved;

    /// <summary>
    /// 利用者が飛ばすことにした版かを調べる。飛ばした版より古い版も、飛ばしたものとする。
    /// </summary>
    /// <param name="next">新しい版。</param>
    /// <param name="skipped">利用者が飛ばすことにした版。</param>
    /// <returns>知らせないなら <see langword="true"/>。</returns>
    public static bool IsSkipped(Version next, string? skipped) =>
        Version.TryParse(skipped, out var version) && next <= version;
}
