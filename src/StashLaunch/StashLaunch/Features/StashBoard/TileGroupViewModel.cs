namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 見出しの付いたマスのまとまり。「カテゴリ」タブでは種類ごとに分け、ほかのタブでは見出しのない1つにする。
/// </summary>
/// <param name="Title">見出し。なければ空。</param>
/// <param name="Tiles">まとまりのマス。行の終わりまで空きのマスで埋めてある。</param>
public sealed record TileGroupViewModel(string Title, IReadOnlyList<StashTileViewModel> Tiles)
{
    /// <summary>見出しを出すかどうか。</summary>
    public bool HasTitle => Title.Length > 0;
}
