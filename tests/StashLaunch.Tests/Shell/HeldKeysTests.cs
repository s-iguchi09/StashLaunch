using StashLaunch.Shell;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="HeldKeys"/> のテスト。
/// </summary>
public class HeldKeysTests
{
    /// <summary>いま押していると読めるキー。</summary>
    private readonly HashSet<int> _pressed = [];

    /// <summary>押してから放すまでの間だけ、押しているとみなす。</summary>
    [Fact]
    public void Any_放すまで押しているとみなす()
    {
        var keys = new HeldKeys(_pressed.Contains);
        keys.Any().Should().BeFalse();

        _pressed.Add('W');
        keys.Press('W');
        keys.Any().Should().BeTrue();

        keys.Release('W');
        keys.Any().Should().BeFalse();
    }

    /// <summary>放した通知が届かなくても、今の状態で放されていれば、次からは押しているとみなさない。</summary>
    [Fact]
    public void Any_放した通知が届かなければ次から忘れる()
    {
        var keys = new HeldKeys(_pressed.Contains);
        _pressed.Add('W');
        keys.Press('W');
        _pressed.Remove('W');

        keys.Any().Should().BeTrue();
        keys.Any().Should().BeFalse();
        _pressed.Add('W');
        keys.Any().Should().BeFalse();
    }

    /// <summary>放しても押したままと読める、日本語キーボードの切り替えのキーは数えない。</summary>
    [Fact]
    public void Press_切り替えのキーは数えない()
    {
        var keys = new HeldKeys(_ => true);

        for (var key = 0xF0; key <= 0xF6; key++)
            keys.Press(key);

        keys.Any().Should().BeFalse();
    }
}
