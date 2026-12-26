using StashLaunch.Shared;
using StashLaunch.Shell;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="GuardedKeyBindings"/> のテスト。
/// </summary>
public class GuardedKeyBindingsTests
{
    /// <summary>実行できるコマンドがあるときだけ、最初の 1 つを実行してキーを処理済みにする。無ければ入力欄に渡す。</summary>
    /// <param name="first">1 つ目を実行できるかどうか。</param>
    /// <param name="second">2 つ目を実行できるかどうか。</param>
    /// <param name="expected">実行されるもの。</param>
    [Theory]
    [InlineData(false, false, "")]
    [InlineData(false, true, "2")]
    [InlineData(true, true, "1")]
    public async Task 実行できる最初の割り当てだけを使う(bool first, bool second, string expected)
    {
        using var worker = new StaWorker("Test");

        var (executed, handled) = await worker.RunAsync(() => Press(Key.Left, first, second));

        executed.Should().Be(expected);
        handled.Should().Be(expected.Length > 0);
    }

    /// <summary>割り当ての無いキーは、入力欄に渡す。</summary>
    [Fact]
    public async Task 割り当ての無いキーは処理しない()
    {
        using var worker = new StaWorker("Test");

        (await worker.RunAsync(() => Press(Key.Right, true, true))).Should().Be((string.Empty, false));
    }

    /// <summary>
    /// ← に 2 つのコマンドを割り当てた入力欄で、キーを押したことにする。STA のスレッドで呼ぶ。
    /// </summary>
    /// <param name="key">押すキー。</param>
    /// <param name="first">1 つ目を実行できるかどうか。</param>
    /// <param name="second">2 つ目を実行できるかどうか。</param>
    /// <returns>実行されたものと、処理済みになったかどうか。</returns>
    private static (string Executed, bool Handled) Press(Key key, bool first, bool second)
    {
        var executed = string.Empty;
        var element = new TextBox();
        var bindings = GuardedKeyBindings.GetBindings(element);
        bindings.Add(new KeyBinding(new FakeCommand(first, () => executed += "1"), Key.Left, ModifierKeys.None));
        bindings.Add(new KeyBinding(new FakeCommand(second, () => executed += "2"), Key.Left, ModifierKeys.None));
        using var source = new HwndSource(new HwndSourceParameters("Test") { WindowStyle = 0, ParentWindow = new nint(-3) });
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        element.RaiseEvent(args);
        return (executed, args.Handled);
    }

    /// <summary>
    /// 実行できるかどうかを決めておくコマンド。
    /// </summary>
    /// <param name="canExecute">実行できるかどうか。</param>
    /// <param name="execute">実行したときの処理。</param>
    private sealed class FakeCommand(bool canExecute, Action execute) : ICommand
    {
        /// <summary>使わない。</summary>
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        /// <summary>
        /// 決めておいた値を返す。
        /// </summary>
        public bool CanExecute(object? parameter) => canExecute;

        /// <summary>
        /// 決めておいた処理を行う。
        /// </summary>
        public void Execute(object? parameter) => execute();
    }
}
