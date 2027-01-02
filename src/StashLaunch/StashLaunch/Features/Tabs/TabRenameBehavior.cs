using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブの名前を変える入力欄の添付プロパティ。編集を始めたらフォーカスを移して全体を選び、
/// <c>Enter</c> かほかへのフォーカスの移動で確定し、<c>Esc</c> でやめる。終わったら元の場所へフォーカスを戻す。
/// </summary>
public static class TabRenameBehavior
{
    /// <summary>名前を変えている途中かどうか。</summary>
    public static readonly DependencyProperty IsEditingProperty = DependencyProperty.RegisterAttached(
        "IsEditing", typeof(bool), typeof(TabRenameBehavior), new PropertyMetadata(false, OnIsEditingChanged));

    /// <summary>確定したときに、入力欄の DataContext を受け取るコマンド。</summary>
    public static readonly DependencyProperty CommitCommandProperty = DependencyProperty.RegisterAttached(
        "CommitCommand", typeof(ICommand), typeof(TabRenameBehavior), new PropertyMetadata(null));

    /// <summary>やめたときに、入力欄の DataContext を受け取るコマンド。</summary>
    public static readonly DependencyProperty CancelCommandProperty = DependencyProperty.RegisterAttached(
        "CancelCommand", typeof(ICommand), typeof(TabRenameBehavior), new PropertyMetadata(null));

    /// <summary>編集を始めたときに、全体を選ばずにキャレットを末尾に置くかどうか。書いている途中の文を続けるときに使う。</summary>
    public static readonly DependencyProperty ContinuesProperty = DependencyProperty.RegisterAttached(
        "Continues", typeof(bool), typeof(TabRenameBehavior), new PropertyMetadata(false));

    /// <summary>編集を始める前にフォーカスのあった要素。要素ごとに持つ。</summary>
    private static readonly DependencyProperty PreviousFocusProperty = DependencyProperty.RegisterAttached(
        "PreviousFocus", typeof(IInputElement), typeof(TabRenameBehavior), new PropertyMetadata(null));

    /// <summary>
    /// <see cref="IsEditingProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>名前を変えている途中かどうか。</returns>
    public static bool GetIsEditing(DependencyObject element) => (bool)element.GetValue(IsEditingProperty);

    /// <summary>
    /// <see cref="IsEditingProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">名前を変えている途中かどうか。</param>
    public static void SetIsEditing(DependencyObject element, bool value) => element.SetValue(IsEditingProperty, value);

    /// <summary>
    /// <see cref="CommitCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetCommitCommand(DependencyObject element) => (ICommand?)element.GetValue(CommitCommandProperty);

    /// <summary>
    /// <see cref="CommitCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetCommitCommand(DependencyObject element, ICommand? value) => element.SetValue(CommitCommandProperty, value);

    /// <summary>
    /// <see cref="ContinuesProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>全体を選ばずにキャレットを末尾に置くかどうか。</returns>
    public static bool GetContinues(DependencyObject element) => (bool)element.GetValue(ContinuesProperty);

    /// <summary>
    /// <see cref="ContinuesProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">全体を選ばずにキャレットを末尾に置くかどうか。</param>
    public static void SetContinues(DependencyObject element, bool value) => element.SetValue(ContinuesProperty, value);

    /// <summary>
    /// <see cref="CancelCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetCancelCommand(DependencyObject element) => (ICommand?)element.GetValue(CancelCommandProperty);

    /// <summary>
    /// <see cref="CancelCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetCancelCommand(DependencyObject element, ICommand? value) => element.SetValue(CancelCommandProperty, value);

    /// <summary>
    /// 編集を始めたらフォーカスを移し、終わったら元へ戻す。
    /// </summary>
    /// <param name="sender">入力欄。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnIsEditingChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box)
            return;

        box.PreviewKeyDown -= OnPreviewKeyDown;
        box.LostKeyboardFocus -= OnLostKeyboardFocus;
        if (e.NewValue is true)
        {
            box.SetValue(PreviousFocusProperty, Keyboard.FocusedElement);
            box.PreviewKeyDown += OnPreviewKeyDown;
            box.LostKeyboardFocus += OnLostKeyboardFocus;

            // 見える状態になってからでないとフォーカスを移せないので、描画の後に行う
            box.Dispatcher.BeginInvoke(() =>
            {
                if (!GetIsEditing(box))
                    return;
                box.Focus();
                if (GetContinues(box))
                    box.CaretIndex = box.Text.Length;
                else
                    box.SelectAll();
            }, System.Windows.Threading.DispatcherPriority.Input);
            return;
        }

        var previous = box.GetValue(PreviousFocusProperty) as IInputElement;
        box.ClearValue(PreviousFocusProperty);
        if (previous is null)
            return;

        // 入力欄が隠れるとフォーカスはウィンドウへ移るので、それを待ってから元へ戻す。ほかの欄へ移っていたら、そのままにする
        box.Dispatcher.BeginInvoke(() =>
        {
            if (Keyboard.FocusedElement is null or Window || ReferenceEquals(Keyboard.FocusedElement, box))
                Keyboard.Focus(previous);
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>
    /// <c>Enter</c> で確定し、<c>Esc</c> でやめる。ほかの割り当て(ウィンドウを隠すなど)には渡さない。
    /// </summary>
    /// <param name="sender">入力欄。</param>
    /// <param name="e">キーの内容。</param>
    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        var command = e.Key switch
        {
            Key.Enter => GetCommitCommand(box),
            Key.Escape => GetCancelCommand(box),
            _ => null,
        };
        if (command is null)
            return;

        e.Handled = true;
        Execute(command, box.DataContext);
    }

    /// <summary>
    /// ほかへフォーカスが移ったら確定する。
    /// </summary>
    /// <param name="sender">入力欄。</param>
    /// <param name="e">フォーカスの内容。</param>
    private static void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (GetIsEditing(box))
            Execute(GetCommitCommand(box), box.DataContext);
    }

    /// <summary>
    /// 実行できるときだけコマンドを実行する。
    /// </summary>
    /// <param name="command">コマンド。</param>
    /// <param name="parameter">引数。</param>
    private static void Execute(ICommand? command, object? parameter)
    {
        if (command?.CanExecute(parameter) == true)
            command.Execute(parameter);
    }
}
