using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// <c>Alt</c> と文字のキーを一緒に押したときに、そのキーのマスを起動する添付プロパティ。検索欄に付ける。
/// </summary>
public static class TileKeyBehavior
{
    /// <summary>押したキーの仮想キーコードを受け取るコマンド。</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(TileKeyBehavior), new PropertyMetadata(null, OnCommandChanged));

    /// <summary>マスの起動に使うキー。ここに無いキー(<c>Alt + F4</c> など)は受け取らない。</summary>
    public static readonly DependencyProperty KeysProperty = DependencyProperty.RegisterAttached(
        "Keys", typeof(KeyboardRows), typeof(TileKeyBehavior), new PropertyMetadata(null));

    /// <summary>
    /// <see cref="CommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    /// <summary>
    /// <see cref="CommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    /// <summary>
    /// <see cref="KeysProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>マスの起動に使うキー。</returns>
    public static KeyboardRows? GetKeys(DependencyObject element) => (KeyboardRows?)element.GetValue(KeysProperty);

    /// <summary>
    /// <see cref="KeysProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">マスの起動に使うキー。</param>
    public static void SetKeys(DependencyObject element, KeyboardRows? value) => element.SetValue(KeysProperty, value);

    /// <summary>
    /// コマンドを設定したら、キーの入力を受け取り始める。
    /// </summary>
    /// <param name="d">要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
            return;

        box.PreviewKeyDown -= OnPreviewKeyDown;
        if (e.NewValue is not null)
            box.PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>
    /// マスの起動に使うキーなら、コマンドを実行して処理済みにする。
    /// </summary>
    /// <param name="sender">検索欄。</param>
    /// <param name="e">キーの入力。</param>
    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl + Alt は、配列によっては文字の入力(AltGr)に使うので受け取らない
        if (e.Key != Key.System || e.KeyboardDevice.Modifiers != ModifierKeys.Alt)
            return;

        // IME の変換中は、文字が見えていても ViewModel の値はまだ空なので、入力欄に出ている文字を見る
        var box = (TextBox)sender;
        var virtualKey = KeyInterop.VirtualKeyFromKey(e.SystemKey);
        if (box.Text.Length > 0 || GetKeys(box)?.Contains(virtualKey) != true || GetCommand(box) is not { } command || !command.CanExecute(virtualKey))
            return;

        // 押し続けたときの 2 回目からは、起動せずに受け取るだけにする。
        // KeyEventArgs.IsRepeat は最後に届いたキーと同じかどうかなので、窓を隠した後に離したキーを、次に押したときも押し続けたとみなしてしまう
        if (!IsHeld(ComponentDispatcher.CurrentKeyboardMessage.lParam))
            command.Execute(virtualKey);
        e.Handled = true;
    }

    /// <summary>
    /// キーを押した知らせが、押し続けたときの 2 回目からのものかを調べる。
    /// </summary>
    /// <param name="lParam">キーを押したメッセージの追加の情報。</param>
    /// <returns>直前も押されていたら <see langword="true"/>。</returns>
    internal static bool IsHeld(nint lParam) => ((long)lParam & (1L << 30)) != 0;
}
