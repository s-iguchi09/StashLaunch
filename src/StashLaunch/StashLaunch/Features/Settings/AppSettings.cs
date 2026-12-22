namespace StashLaunch.Features.Settings;

/// <summary>
/// settings.json に保存する利用者の設定。書かれていない項目は既定値になる。
/// </summary>
public sealed record AppSettings
{
    /// <summary>
    /// 窓を出すホットキーの既定値。
    /// PowerToys の既定キー(Run の Alt+Space、コマンドパレットの Win+Alt+Space など)と重ならないものを選んでいる。
    /// </summary>
    public const string DefaultShowHotkey = "Alt+Shift+Space";

    /// <summary>窓を出すホットキー。「Ctrl+Alt+S」のように書く。</summary>
    public string ShowHotkey { get; init; } = DefaultShowHotkey;

    /// <summary>検索の索引に入れるフォルダ(絶対パス)。中のファイルとフォルダを、下の階層まで索引に入れる。</summary>
    public IReadOnlyList<string> IndexFolders { get; init; } = [];
}
