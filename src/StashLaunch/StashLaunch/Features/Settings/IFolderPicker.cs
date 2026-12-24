namespace StashLaunch.Features.Settings;

/// <summary>
/// フォルダを選ばせる。テストで画面を出さずに済むよう、ダイアログの操作をここに分ける。
/// </summary>
public interface IFolderPicker
{
    /// <summary>
    /// フォルダを選ばせる。
    /// </summary>
    /// <returns>選んだフォルダ。選ばなければ <see langword="null"/>。</returns>
    string? Pick();
}
