namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定画面の選択肢1つ。値と、表示する名前の組。
/// </summary>
/// <typeparam name="T">値の型。</typeparam>
/// <param name="Value">値。</param>
/// <param name="Label">表示する名前。</param>
public sealed record SettingsChoice<T>(T Value, string Label);
