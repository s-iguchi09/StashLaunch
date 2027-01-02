using R3;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面に出す、ウィンドウを開く隅か端の選択肢。画面の形に並べる。
/// </summary>
/// <param name="Label">名前。</param>
/// <param name="Row">並べる行。</param>
/// <param name="Column">並べる列。</param>
/// <param name="IsSelected">選んでいるかどうか。</param>
public sealed record SummonPlaceChoice(string Label, int Row, int Column, BindableReactiveProperty<bool> IsSelected);
