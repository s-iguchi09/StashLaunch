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

    /// <summary><c>Alt</c> だけと一緒に押した、割り当てのあるキーだけを受け取る。</summary>
    [Fact]
    public void Altと割り当てのあるキーだけを受け取る() => RunInSta(() =>
    {
        Press(Key.Q, string.Empty, true, AltKey).Should().Be((true, "Q"));
        Press(Key.F4, string.Empty, true, AltKey).Should().Be((false, ""));
        Press(Key.Space, string.Empty, true, AltKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, true, AltKey, CtrlKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, true, AltKey, ShiftKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, true).Should().Be((false, ""));
    });

    /// <summary>検索欄に文字(変換中の文字を含む)があるときと、コマンドを実行できないときは、受け取らない。</summary>
    [Fact]
    public void 検索欄に文字があるときは受け取らない() => RunInSta(() =>
    {
        Press(Key.Q, "あ", true, AltKey).Should().Be((false, ""));
        Press(Key.Q, string.Empty, false, AltKey).Should().Be((false, ""));
    });

    /// <summary>押し続けたときの2回目からは、起動せずに受け取るだけにする。</summary>
    [Fact]
    public void 押し続けても起動は1回だけにする() => RunInSta(() =>
    {
        SetKeyboardMessage(0x20100001);
        Press(Key.Q, string.Empty, true, AltKey).Should().Be((true, "Q"));
        SetKeyboardMessage(0x60100001);
        Press(Key.Q, string.Empty, true, AltKey).Should().Be((true, ""));
    });

    /// <summary>押し続けたかどうかは、押す直前もそのキーが押されていたか(ビット 30)で決める。</summary>
    /// <param name="lParam">メッセージの追加の情報。</param>
    /// <param name="expected">押し続けたとみなすか。</param>
    [Theory]
    [InlineData(0x20100001, false)]
    [InlineData(0x60100001, true)]
    public void IsHeld_直前も押されていたら押し続けたとみなす(int lParam, bool expected) => TileKeyBehavior.IsHeld(lParam).Should().Be(expected);

    /// <summary>
    /// 検索欄にキーの入力を起こす。
    /// </summary>
    /// <param name="key">キー。</param>
    /// <param name="text">検索欄の文字。</param>
    /// <param name="canExecute">コマンドを実行できるか。</param>
    /// <param name="modifiers">一緒に押しているキーの仮想キーコード。</param>
    /// <returns>処理済みになったかと、コマンドが受け取ったキーの文字。</returns>
    private static (bool Handled, string Keys) Press(Key key, string text, bool canExecute, params int[] modifiers)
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

        // ウィンドウは開かず、前面も変えない
        using var source = new HwndSource(new HwndSourceParameters { ParentWindow = -3, WindowStyle = 0 }) { RootVisual = box };
        var e = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        if (modifiers.Contains(AltKey))
            typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, null);
        box.RaiseEvent(e);
        return (e.Handled, received);
    }

    /// <summary>
    /// 呼び出したスレッドの、処理中のキーのメッセージを変える。WPF の外からは設定できないので、内部の設定を呼ぶ。
    /// </summary>
    /// <param name="lParam">メッセージの追加の情報。</param>
    private static void SetKeyboardMessage(int lParam) =>
        typeof(ComponentDispatcher).GetProperty("UnsecureCurrentKeyboardMessage", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, new MSG { lParam = lParam });

    /// <summary>
    /// UI の要素を作れるスレッドで実行する。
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
