using R3;
using StashLaunch.Features.StashBoard;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="TileKeyBehavior"/> の、受け取るキーと検索欄に譲るキーのテスト。
/// 実際のキーは送らず、テストのスレッドの中のキーの状態だけを変えて、入力のイベントを起こす。
/// </summary>
public class TileKeyBehaviorTests
{
    /// <summary>左の <c>Alt</c> の仮想キーコード。</summary>
    private const int AltKey = 0xA4;

    /// <summary>左の <c>Ctrl</c> の仮想キーコード。</summary>
    private const int CtrlKey = 0xA2;

    /// <summary>左の <c>Shift</c> の仮想キーコード。</summary>
    private const int ShiftKey = 0xA0;

    /// <summary><c>Alt</c> だけと一緒に押した、割り当てのあるキーだけを受け取る。押し続けたときは起動しない。</summary>
    [Fact]
    public void Altと割り当てのあるキーだけを受け取る() => RunInSta(() =>
    {
        Press(Key.Q, string.Empty, true, false, AltKey).Should().Be((true, "Q"));
        Press(Key.Q, string.Empty, true, true, AltKey).Should().Be((true, ""));
        Press(Key.F4, string.Empty, true, false, AltKey).Should().Be((false, ""));
        Press(Key.Space, string.Empty, true, false, AltKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, true, false, AltKey, CtrlKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, true, false, AltKey, ShiftKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, true, false).Should().Be((false, ""));
    });

    /// <summary>検索欄に文字(変換中の文字を含む)があるときと、コマンドを実行できないときは、受け取らない。</summary>
    [Fact]
    public void 検索欄に文字があるときは受け取らない() => RunInSta(() =>
    {
        Press(Key.Q, "あ", true, false, AltKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, false, false, AltKey).Should().Be((false, ""));
    });

    /// <summary>
    /// 検索欄にキーの入力を起こす。
    /// </summary>
    /// <param name="key">キー。</param>
    /// <param name="text">検索欄の文字。</param>
    /// <param name="canExecute">コマンドを実行できるか。</param>
    /// <param name="isRepeat">押し続けたときの 2 回目からの入力か。</param>
    /// <param name="modifiers">一緒に押しているキーの仮想キーコード。</param>
    /// <returns>処理済みになったかと、コマンドが受け取ったキーの文字。</returns>
    private static (bool Handled, string Keys) Press(Key key, string text, bool canExecute, bool isRepeat, params int[] modifiers)
    {
        var state = new byte[256];
        foreach (var modifier in modifiers)
            state[modifier] = state[modifier switch { AltKey => 0x12, CtrlKey => 0x11, _ => 0x10 }] = 0x80;
        SetKeyboardState(state).Should().BeTrue();

        var received = string.Empty;
        using var command = Observable.Return(canExecute).ToReactiveCommand<int>(canExecute);
        using var subscription = command.Subscribe(virtualKey => received += (char)virtualKey);
        var box = new TextBox { Text = text };
        TileKeyBehavior.SetKeys(box, KeyboardRowsTests.Create(KeyboardRowsTests.Japanese));
        TileKeyBehavior.SetCommand(box, command);

        // 窓は出さず、前面も変えない
        using var source = new HwndSource(new HwndSourceParameters { ParentWindow = -3, WindowStyle = 0 }) { RootVisual = box };
        var e = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        if (modifiers.Contains(AltKey))
            typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, null);
        typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, [isRepeat]);
        box.RaiseEvent(e);
        return (e.Handled, received);
    }

    /// <summary>
    /// 画面の要素を作れるスレッドで実行する。
    /// </summary>
    /// <param name="action">実行する処理。</param>
    private static void RunInSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(30)).Should().BeTrue();
        failure.Should().BeNull();
    }

    /// <summary>呼び出したスレッドの、キーの状態を変える。ほかのスレッドやアプリには影響しない。</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKeyboardState(byte[] state);
}
