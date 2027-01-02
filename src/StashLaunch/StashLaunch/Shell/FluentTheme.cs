using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// Windows のライト/ダークに合わせた見た目を適用する。
/// ThemeMode は実験的な API なので、使う場所をここだけにする。
/// </summary>
internal static class FluentTheme
{
    /// <summary>
    /// アプリ全体へ適用する。ウィンドウを作る前に呼ぶ。
    /// </summary>
    /// <param name="application">適用先。</param>
    public static void Apply(Application application)
    {
#pragma warning disable WPF0001 // 実験的な API
        application.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
    }
}
