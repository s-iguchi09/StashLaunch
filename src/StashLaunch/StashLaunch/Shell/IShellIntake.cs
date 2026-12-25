namespace StashLaunch.Shell;

/// <summary>
/// 本体が受け付ける操作(ホットキー、マウス、トレイ、右クリックメニュー、2つ目の起動)の入り口。
/// </summary>
public interface IShellIntake
{
    /// <summary>
    /// 新しい操作の受け付けをやめる。すでに受け付けた操作は、そのまま続ける。UI スレッドで呼ぶ。
    /// </summary>
    /// <returns>やめ終えたら完了するタスク。</returns>
    Task StopAcceptingAsync();
}
