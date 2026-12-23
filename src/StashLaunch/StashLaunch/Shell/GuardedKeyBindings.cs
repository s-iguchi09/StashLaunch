using System.Windows;
using System.Windows.Input;

namespace StashLaunch.Shell;

/// <summary>
/// コマンドを実行できるときだけキーを受け取る、キーの割り当ての添付プロパティ。
/// </summary>
/// <remarks>
/// <see cref="UIElement.InputBindings"/> の <see cref="KeyBinding"/> は、<see cref="RoutedCommand"/> でないコマンドだと、
/// 実行できないとき(<see cref="ICommand.CanExecute"/> が <see langword="false"/>)もキーを処理済みにする。
/// そのため検索欄に置くと、文字があるときに矢印キーや <c>Delete</c> が検索欄に届かない。
/// ここでは実行できたときだけ処理済みにし、実行できないときは要素自身の処理(検索欄の編集)に任せる。
/// </remarks>
public static class GuardedKeyBindings
{
    /// <summary>キーの割り当ての一覧を持つ添付プロパティ。</summary>
    public static readonly DependencyProperty BindingsProperty = DependencyProperty.RegisterAttached(
        "BindingsCore",
        typeof(FreezableCollection<KeyBinding>),
        typeof(GuardedKeyBindings),
        new PropertyMetadata(null, OnBindingsChanged));

    /// <summary>
    /// キーの割り当ての一覧を取得する。無ければ作って設定する(XAML で子要素として書けるようにするため)。
    /// </summary>
    /// <remarks>
    /// 一覧は <see cref="Freezable"/> なので、設定した要素の DataContext を引き継ぎ、中のバインディングが解決される。
    /// </remarks>
    /// <param name="element">要素。</param>
    /// <returns>キーの割り当ての一覧。</returns>
    public static FreezableCollection<KeyBinding> GetBindings(UIElement element)
    {
        if (element.GetValue(BindingsProperty) is not FreezableCollection<KeyBinding> bindings)
        {
            bindings = [];
            element.SetValue(BindingsProperty, bindings);
        }

        return bindings;
    }

    /// <summary>
    /// 一覧を設定したら、キーの入力を受け取り始める。
    /// </summary>
    /// <param name="d">要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnBindingsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
            return;

        element.PreviewKeyDown -= OnPreviewKeyDown;
        if (e.NewValue is not null)
            element.PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>
    /// 押したキーに合う割り当てを探し、コマンドを実行できるときだけ実行して処理済みにする。
    /// </summary>
    /// <param name="sender">要素。</param>
    /// <param name="e">キーの入力。</param>
    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not UIElement element || element.GetValue(BindingsProperty) is not FreezableCollection<KeyBinding> bindings)
            return;

        // IME が変換中に使うキー(確定の Enter、候補を選ぶ上下など)は IME に渡す。
        // KeyGesture は IME が処理したキーも元のキーとして一致させるので、ここで除く
        if (e.Key == Key.ImeProcessed)
            return;

        foreach (var binding in bindings)
        {
            if (binding.Command is not { } command || !binding.Gesture.Matches(element, e))
                continue;

            // 同じキーの割り当てが複数あれば、実行できる最初のものを使う
            if (!command.CanExecute(binding.CommandParameter))
                continue;

            command.Execute(binding.CommandParameter);
            e.Handled = true;
            return;
        }
    }
}
