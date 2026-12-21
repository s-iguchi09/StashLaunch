using StashLaunch.Features.Settings;
using StashLaunch.Shell;
using System.Windows.Input;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="HotkeyGesture"/> のテスト。
/// </summary>
public class HotkeyGestureTests
{
    /// <summary>正しい書き方を読み取れる。</summary>
    [Theory]
    [InlineData("Alt+Space", ModifierKeys.Alt, Key.Space, 0x20)]
    [InlineData(" ctrl + ALT + s ", ModifierKeys.Control | ModifierKeys.Alt, Key.S, 0x53)]
    [InlineData("Control+Shift+5", ModifierKeys.Control | ModifierKeys.Shift, Key.D5, 0x35)]
    [InlineData("Win+F2", ModifierKeys.Windows, Key.F2, 0x71)]
    [InlineData("F9", ModifierKeys.None, Key.F9, 0x78)]
    public void TryParse_正しい書き方なら読み取れる(string text, ModifierKeys modifiers, Key key, uint virtualKey)
    {
        HotkeyGesture.TryParse(text, out var gesture).Should().BeTrue();
        gesture.Should().Be(new HotkeyGesture(modifiers, key));
        gesture.VirtualKey.Should().Be(virtualKey);
    }

    /// <summary>誤った書き方や、普段の入力を奪うキーを断る。</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Alt")]
    [InlineData("Alt+")]
    [InlineData("Space+Alt")]
    [InlineData("Alt+Alt+Space")]
    [InlineData("Alt+Foo")]
    [InlineData("Alt+18")]
    [InlineData("Alt+LeftCtrl")]
    [InlineData("Ctrl+A,B")]
    [InlineData("Alt+None")]
    [InlineData("A")]
    [InlineData("Shift+A")]
    public void TryParse_使えない書き方なら断る(string? text) =>
        HotkeyGesture.TryParse(text, out _).Should().BeFalse();

    /// <summary>既定値が読み取れ、PowerToys Run の既定キーと重ならない。</summary>
    [Fact]
    public void 既定値は読み取れてPowerToysRunと重ならない()
    {
        HotkeyGesture.TryParse(AppSettings.DefaultShowHotkey, out var gesture).Should().BeTrue();
        gesture.Should().NotBe(new HotkeyGesture(ModifierKeys.Alt, Key.Space));
    }
}
