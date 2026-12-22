using StashLaunch.Shared.Interop;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// マスのクリックとドラッグを扱う添付プロパティ。クリックで起動し、ドラッグでグリッドの中を動かすか、窓の外へ出して外す。
/// </summary>
public static class TileInteractionBehavior
{
    /// <summary>クリックしたときに、マスの ViewModel を受け取るコマンド。</summary>
    public static readonly DependencyProperty ClickCommandProperty = DependencyProperty.RegisterAttached(
        "ClickCommand", typeof(ICommand), typeof(TileInteractionBehavior), new PropertyMetadata(null, OnClickCommandChanged));

    /// <summary>窓の外へドラッグして離したときに、マスの ViewModel を受け取るコマンド。</summary>
    public static readonly DependencyProperty DragOutCommandProperty = DependencyProperty.RegisterAttached(
        "DragOutCommand", typeof(ICommand), typeof(TileInteractionBehavior), new PropertyMetadata(null));

    /// <summary>true になったときに、要素をスクロールして見える位置に出す。キーボードで選んだマスに使う。</summary>
    public static readonly DependencyProperty BringIntoViewWhenProperty = DependencyProperty.RegisterAttached(
        "BringIntoViewWhen", typeof(bool), typeof(TileInteractionBehavior), new PropertyMetadata(false, OnBringIntoViewWhenChanged));

    /// <summary>ボタンを押した位置。押していなければ <see langword="null"/>。要素ごとに持つ。</summary>
    private static readonly DependencyProperty PressedPointProperty = DependencyProperty.RegisterAttached(
        "PressedPoint", typeof(Point?), typeof(TileInteractionBehavior), new PropertyMetadata(null));

    /// <summary>
    /// <see cref="ClickCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetClickCommand(DependencyObject element) => (ICommand?)element.GetValue(ClickCommandProperty);

    /// <summary>
    /// <see cref="ClickCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetClickCommand(DependencyObject element, ICommand? value) => element.SetValue(ClickCommandProperty, value);

    /// <summary>
    /// <see cref="DragOutCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetDragOutCommand(DependencyObject element) => (ICommand?)element.GetValue(DragOutCommandProperty);

    /// <summary>
    /// <see cref="DragOutCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetDragOutCommand(DependencyObject element, ICommand? value) => element.SetValue(DragOutCommandProperty, value);

    /// <summary>
    /// <see cref="BringIntoViewWhenProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>見える位置に出すかどうか。</returns>
    public static bool GetBringIntoViewWhen(DependencyObject element) => (bool)element.GetValue(BringIntoViewWhenProperty);

    /// <summary>
    /// <see cref="BringIntoViewWhenProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">見える位置に出すかどうか。</param>
    public static void SetBringIntoViewWhen(DependencyObject element, bool value) => element.SetValue(BringIntoViewWhenProperty, value);

    /// <summary>
    /// true になったら、要素を見える位置までスクロールする。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnBringIntoViewWhenChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement element)
            element.BringIntoView();
    }

    /// <summary>
    /// コマンドが設定されたら、マウスのイベントを受け取り始める。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnClickCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not UIElement element)
            return;

        element.MouseLeftButtonDown -= OnMouseDown;
        element.MouseMove -= OnMouseMove;
        element.MouseLeftButtonUp -= OnMouseUp;
        if (e.NewValue is null)
            return;

        element.MouseLeftButtonDown += OnMouseDown;
        element.MouseMove += OnMouseMove;
        element.MouseLeftButtonUp += OnMouseUp;
    }

    /// <summary>
    /// 押した位置を覚える。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">マウスの内容。</param>
    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var element = (UIElement)sender;
        if (GetTile(element) is null)
            return;

        element.SetValue(PressedPointProperty, e.GetPosition(element));
        element.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>
    /// 押したまま少し動かしたら、ドラッグを始める。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">マウスの内容。</param>
    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        var element = (UIElement)sender;
        if (element.GetValue(PressedPointProperty) is not Point pressed || e.LeftButton != MouseButtonState.Pressed)
            return;

        var moved = e.GetPosition(element) - pressed;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        element.ClearValue(PressedPointProperty);
        element.ReleaseMouseCapture();
        if (GetTile(element) is { Item: { } item } tile)
            Drag(element, tile, item.Id);
    }

    /// <summary>
    /// 押した位置から動かさずに離したら、クリックとして扱う。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">マウスの内容。</param>
    private static void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        var element = (UIElement)sender;
        if (element.GetValue(PressedPointProperty) is null)
            return;

        element.ClearValue(PressedPointProperty);
        element.ReleaseMouseCapture();
        e.Handled = true;
        if (element.IsMouseOver && GetTile(element) is { } tile)
            Execute(GetClickCommand(element), tile);
    }

    /// <summary>
    /// 項目をドラッグする。窓の外で離したら外す。<c>Esc</c> で取り消したときは何もしない。
    /// </summary>
    /// <param name="element">マスの要素。</param>
    /// <param name="tile">マス。</param>
    /// <param name="itemId">項目の ID。</param>
    private static void Drag(UIElement element, StashTileViewModel tile, long itemId)
    {
        // アプリ専用のデータ形式だけを渡す。ファイルの形式で渡すと、離した先のフォルダに実物が複製されるおそれがある
        var data = new DataObject(StashDropBehavior.ItemFormat, itemId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var isCancelled = false;

        // Esc のほか、ドラッグ中に別のボタンを押したときも、WPF は取り消しにする
        const DragDropKeyStates otherButtons = DragDropKeyStates.RightMouseButton | DragDropKeyStates.MiddleMouseButton;
        QueryContinueDragEventHandler onQueryContinue = (_, args) =>
            isCancelled |= args.EscapePressed || (args.KeyStates & otherButtons) != 0;

        element.QueryContinueDrag += onQueryContinue;
        StashDropBehavior.DraggingItemId = itemId;
        DragDropEffects result;
        try
        {
            result = DragDrop.DoDragDrop(element, data, DragDropEffects.Move);
        }
        finally
        {
            StashDropBehavior.DraggingItemId = null;
            element.QueryContinueDrag -= onQueryContinue;
        }

        if (result == DragDropEffects.None && !isCancelled && IsCursorOutsideWindow(element))
            Execute(GetDragOutCommand(element), tile);
    }

    /// <summary>
    /// カーソルが、要素のある窓の外にあるかを調べる。
    /// </summary>
    /// <param name="element">要素。</param>
    /// <returns>外なら <see langword="true"/>。</returns>
    private static bool IsCursorOutsideWindow(UIElement element)
    {
        if (Window.GetWindow(element) is not { } window || !User32.GetCursorPos(out var cursor))
            return false;

        var handle = new WindowInteropHelper(window).Handle;
        if (!User32.GetWindowRect(handle, out var rect))
            return false;

        return cursor.X < rect.Left || cursor.X >= rect.Right || cursor.Y < rect.Top || cursor.Y >= rect.Bottom;
    }

    /// <summary>
    /// 要素のマスを取り出す。
    /// </summary>
    /// <param name="element">要素。</param>
    /// <returns>項目のあるマス。空きのマスなら <see langword="null"/>。</returns>
    private static StashTileViewModel? GetTile(UIElement element) =>
        element is FrameworkElement { DataContext: StashTileViewModel { IsEmpty: false } tile } ? tile : null;

    /// <summary>
    /// 実行できるときだけコマンドを実行する。
    /// </summary>
    /// <param name="command">コマンド。</param>
    /// <param name="parameter">引数。</param>
    private static void Execute(ICommand? command, object parameter)
    {
        if (command?.CanExecute(parameter) == true)
            command.Execute(parameter);
    }
}
