namespace StashLaunch.Features.Settings;

/// <summary>
/// フォルダを選ばせる。テストでダイアログを出さずに済むよう、その操作をここに分ける。
/// </summary>
public interface IFolderPicker
{
    /// <summary>
    /// フォルダを選ばせる。
    /// </summary>
    /// <returns>選んだフォルダ。選ばなければ <see langword="null"/>。</returns>
    string? Pick();
}
