namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面。テストでウィンドウを作らずに済むよう、ウィンドウの操作をここに分ける。
/// </summary>
public interface ISettingsWindow
{
    /// <summary>
    /// ウィンドウを開く。開いていれば前に出す。
    /// </summary>
    void Show();
}
