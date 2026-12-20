using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;

namespace StashLaunch.Shell;

/// <summary>
/// 修飾キーと1つのキーからなるホットキー。
/// </summary>
/// <param name="Modifiers">修飾キー。</param>
/// <param name="Key">キー。</param>
public readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    /// <summary>Windows の仮想キーコード。</summary>
    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    /// <summary>
    /// 「Ctrl+Alt+S」のような文字列を読み取る。
    /// 普段の入力を奪わないよう、Ctrl、Alt、Win のどれも無いキーはファンクションキーだけを認める。
    /// </summary>
    /// <param name="text">読み取る文字列。大文字と小文字は区別しない。</param>
    /// <param name="gesture">読み取ったホットキー。</param>
    /// <returns>読み取れたら <see langword="true"/>。</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            if (ParseModifier(part) is not { } modifier || modifiers.HasFlag(modifier))
                return false;
            modifiers |= modifier;
        }

        if (!TryParseKey(parts[^1], out var key))
            return false;

        var isFunctionKey = key is >= Key.F1 and <= Key.F24;
        if (!isFunctionKey && (modifiers & ~ModifierKeys.Shift) == ModifierKeys.None)
            return false;

        gesture = new(modifiers, key);
        return true;
    }

    /// <summary>
    /// 修飾キーの名前を読み取る。
    /// </summary>
    /// <param name="text">名前。</param>
    /// <returns>修飾キー。修飾キーの名前でなければ <see langword="null"/>。</returns>
    private static ModifierKeys? ParseModifier(string text) => text.ToUpperInvariant() switch
    {
        "CTRL" or "CONTROL" => ModifierKeys.Control,
        "ALT" => ModifierKeys.Alt,
        "SHIFT" => ModifierKeys.Shift,
        "WIN" or "WINDOWS" => ModifierKeys.Windows,
        _ => null,
    };

    /// <summary>
    /// 修飾キー以外のキーの名前を読み取る。
    /// </summary>
    /// <param name="text">名前。</param>
    /// <param name="key">読み取ったキー。</param>
    /// <returns>ホットキーに使えるキーなら <see langword="true"/>。</returns>
    private static bool TryParseKey(string text, out Key key)
    {
        // Enum.TryParse はカンマで区切った名前を OR で結合するため、1つのキーとして扱えない
        if (text.Contains(','))
        {
            key = Key.None;
            return false;
        }

        // Enum.TryParse は「5」を番号として解釈するため、数字キーは先に名前へ直す
        if (text.Length == 1 && char.IsAsciiDigit(text[0]))
            text = $"D{text}";

        return Enum.TryParse(text, ignoreCase: true, out key)
            && !int.TryParse(text, out _)
            && Enum.IsDefined(key)
            && key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            && KeyInterop.VirtualKeyFromKey(key) != 0;
    }
}
