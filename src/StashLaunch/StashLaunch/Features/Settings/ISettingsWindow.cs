namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓。テストで窓を作らずに済むよう、窓の操作をここに分ける。
/// </summary>
public interface ISettingsWindow
{
    /// <summary>
    /// 窓を開く。開いていれば前に出す。
    /// </summary>
    void Show();
}
