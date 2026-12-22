using StashLaunch.Features.StashBoard;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// 検索の索引に入れた 1 件。アプリ、ファイル、フォルダのどれか。
/// </summary>
/// <param name="Kind">種類。</param>
/// <param name="Target">起動する対象(パスか、アプリの「shell:AppsFolder\」で始まる名前)。</param>
/// <param name="Name">表示する名前。</param>
/// <param name="Detail">名前の下に添える説明(フォルダのパスなど)。</param>
public sealed record IndexEntry(StashItemKind Kind, string Target, string Name, string Detail)
{
    /// <summary>アプリの対象の前に付ける文字列。</summary>
    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    /// <summary>
    /// 起動やアイコンの取得に使えるよう、Stash の項目の形にする。登録はしていないので ID は 0。
    /// </summary>
    /// <returns>Stash の項目の形。</returns>
    public StashItem ToStashItem() => new(0, 0, Kind, Target, Name, 0);
}
