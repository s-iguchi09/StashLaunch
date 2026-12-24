namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓の選択肢 1 つ。値と、画面に出す名前の組。
/// </summary>
/// <typeparam name="T">値の型。</typeparam>
/// <param name="Value">値。</param>
/// <param name="Label">画面に出す名前。</param>
public sealed record SettingsChoice<T>(T Value, string Label);
