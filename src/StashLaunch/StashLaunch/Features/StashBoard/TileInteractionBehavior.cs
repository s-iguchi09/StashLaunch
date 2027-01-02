using StashLaunch.Shared.Interop;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// マスのクリックとドラッグを扱う添付プロパティ。クリックで起動し、ドラッグでグリッドの中を動かすか、ウィンドウの外へ出して外す。
/// </summary>
public static class TileInteractionBehavior
{
    /// <summary>クリックしたときに、マスの ViewModel を受け取るコマンド。</summary>
    public static readonly DependencyProperty ClickCommandProperty = DependencyProperty.RegisterAttached(
        "ClickCommand", typeof(ICommand), typeof(TileInteractionBehavior), new PropertyMetadata(null, OnClickCommandChanged));

    /// <summary>ウィンドウの外へドラッグして離したときに、マスの ViewModel を受け取るコマンド。</summary>
    public static readonly DependencyProperty DragOutCommandProperty = DependencyProperty.RegisterAttached(
        "DragOutCommand", typeof(ICommand), typeof(TileInteractionBehavior), new PropertyMetadata(null));

    /// <summary>true になったときに、要素をスクロールして見える位置に出す。キーボードで選んだマスに使う。</summary>
    public static readonly DependencyProperty BringIntoViewWhenProperty = DependencyProperty.RegisterAttached(
        "BringIntoViewWhen", typeof(bool), typeof(TileInteractionBehavior), new PropertyMetadata(false, OnBringIntoViewWhenChanged));

    /// <summary>マウスをしばらく置いたときに、マスの ViewModel を受け取るコマンド。フォルダの展開に使う。</summary>
    public static readonly DependencyProperty HoverCommandProperty = DependencyProperty.RegisterAttached(
        "HoverCommand", typeof(ICommand), typeof(TileInteractionBehavior), new PropertyMetadata(null, OnHoverCommandChanged));

    /// <summary>ScrollViewer 自身がスクロールしたときに実行するコマンド。中の別の ScrollViewer のスクロールでは実行しない。</summary>
    public static readonly DependencyProperty ScrollCommandProperty = DependencyProperty.RegisterAttached(
        "ScrollCommand", typeof(ICommand), typeof(TileInteractionBehavior), new PropertyMetadata(null, OnScrollCommandChanged));

    /// <summary>マウスを置いてから、置いたとみなすまでの時間。</summary>
    private static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(450);

    /// <summary>選んだマスを見せるためにスクロールしている途中かどうか。スクロールする ScrollViewer ごとに持つ。</summary>
    private static readonly DependencyProperty BringingIntoViewProperty = DependencyProperty.RegisterAttached(
        "BringingIntoView", typeof(bool), typeof(TileInteractionBehavior), new PropertyMetadata(false));

    /// <summary>マウスを置いたとみなすまでのタイマー。要素ごとに持つ。</summary>
    private static readonly DependencyProperty HoverTimerProperty = DependencyProperty.RegisterAttached(
        "HoverTimer", typeof(DispatcherTimer), typeof(TileInteractionBehavior), new PropertyMetadata(null));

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
    /// <see cref="HoverCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetHoverCommand(DependencyObject element) => (ICommand?)element.GetValue(HoverCommandProperty);

    /// <summary>
    /// <see cref="HoverCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetHoverCommand(DependencyObject element, ICommand? value) => element.SetValue(HoverCommandProperty, value);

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
        if (e.NewValue is not true || sender is not FrameworkElement element)
            return;

        // 選んだマスを見せるためのスクロールは、利用者のスクロールではないので、展開した一覧を閉じない。
        // スクロールの通知はレイアウトの中で届くので、レイアウトが終わるまでの間、マスを含む ScrollViewer でだけ除く
        if (FindScrollViewer(element) is { } viewer)
        {
            viewer.SetValue(BringingIntoViewProperty, true);
            element.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => viewer.ClearValue(BringingIntoViewProperty));
        }
        element.BringIntoView();
    }

    /// <summary>
    /// 要素を含む、いちばん近い ScrollViewer を探す。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>ScrollViewer。なければ <see langword="null"/>。</returns>
    private static System.Windows.Controls.ScrollViewer? FindScrollViewer(DependencyObject element)
    {
        for (var current = System.Windows.Media.VisualTreeHelper.GetParent(element); current is not null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
        {
            if (current is System.Windows.Controls.ScrollViewer viewer)
                return viewer;
        }
        return null;
    }

    /// <summary>
    /// コマンドが設定されたら、マウスの出入りを受け取り始める。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnHoverCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not UIElement element)
            return;

        element.MouseEnter -= OnMouseEnter;
        element.MouseLeave -= OnMouseLeave;
        StopHoverTimer(element);
        if (e.NewValue is null)
            return;

        element.MouseEnter += OnMouseEnter;
        element.MouseLeave += OnMouseLeave;
    }

    /// <summary>
    /// マウスが入ったら、しばらく置いたかを測り始める。ボタンを押している間(ドラッグなど)は測らない。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">マウスの内容。</param>
    private static void OnMouseEnter(object sender, MouseEventArgs e)
    {
        var element = (UIElement)sender;
        StopHoverTimer(element);
        if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed)
            return;

        var timer = new DispatcherTimer(HoverDelay, DispatcherPriority.Input, (_, _) =>
        {
            StopHoverTimer(element);
            // 入った後にボタンを押して、動かさずに押したままのこともあるので、測り終えたときにも確かめる
            if (Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed)
                return;
            if (element.IsMouseOver && element is FrameworkElement { DataContext: StashTileViewModel tile })
                Execute(GetHoverCommand(element), tile);
        }, element.Dispatcher);
        element.SetValue(HoverTimerProperty, timer);
    }

    /// <summary>
    /// マウスが出たら、測るのをやめる。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">マウスの内容。</param>
    private static void OnMouseLeave(object sender, MouseEventArgs e) => StopHoverTimer((UIElement)sender);

    /// <summary>
    /// しばらく置いたかを測るタイマーを止める。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    private static void StopHoverTimer(UIElement element)
    {
        if (element.GetValue(HoverTimerProperty) is DispatcherTimer timer)
        {
            timer.Stop();
            element.ClearValue(HoverTimerProperty);
        }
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
        StopHoverTimer(element);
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
    /// 項目をドラッグする。ウィンドウの外で離したら外す。<c>Esc</c> で取り消したときは何もしない。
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
    /// カーソルが、要素のあるウィンドウの外にあるかを調べる。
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
    /// スクロールしたときのコマンドを取得する。
    /// </summary>
    /// <param name="element">対象の ScrollViewer。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetScrollCommand(DependencyObject element) => (ICommand?)element.GetValue(ScrollCommandProperty);

    /// <summary>
    /// スクロールしたときのコマンドを設定する。
    /// </summary>
    /// <param name="element">対象の ScrollViewer。</param>
    /// <param name="value">コマンド。</param>
    public static void SetScrollCommand(DependencyObject element, ICommand? value) => element.SetValue(ScrollCommandProperty, value);

    /// <summary>
    /// スクロールしたときのコマンドが設定されたら、スクロールを受け取り始める。
    /// </summary>
    /// <param name="d">対象の ScrollViewer。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnScrollCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not System.Windows.Controls.ScrollViewer viewer)
            return;

        viewer.ScrollChanged -= OnScrollChanged;
        viewer.PreviewMouseWheel -= OnUserScrollInput;
        viewer.PreviewMouseDown -= OnUserScrollInput;
        if (e.NewValue is not null)
        {
            viewer.ScrollChanged += OnScrollChanged;
            viewer.PreviewMouseWheel += OnUserScrollInput;
            viewer.PreviewMouseDown += OnUserScrollInput;
        }
    }

    /// <summary>
    /// 利用者がホイールやスクロールバーで動かし始めたら、選んだマスを見せるための除外をやめる。そのスクロールでは、展開した一覧を閉じる。
    /// </summary>
    /// <param name="sender">対象の ScrollViewer。</param>
    /// <param name="e">入力の内容。</param>
    private static void OnUserScrollInput(object sender, InputEventArgs e) =>
        ((DependencyObject)sender).ClearValue(BringingIntoViewProperty);

    /// <summary>
    /// ScrollViewer 自身が動いたときだけ、コマンドを実行する。展開した一覧の中のスクロールは、ここまで伝わってきても無視する。
    /// </summary>
    /// <remarks>
    /// マスを作り直して中身の大きさが変わったときや、選んだマスを見せるために動いたときは、利用者のスクロールではないので無視する。
    /// </remarks>
    /// <param name="sender">対象の ScrollViewer。</param>
    /// <param name="e">スクロールの内容。</param>
    private static void OnScrollChanged(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        if ((bool)((DependencyObject)sender).GetValue(BringingIntoViewProperty) || !ReferenceEquals(e.OriginalSource, sender) || (e.VerticalChange == 0 && e.HorizontalChange == 0))
            return;
        if (e.ExtentHeightChange != 0 || e.ExtentWidthChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
            return;

        var command = GetScrollCommand((DependencyObject)sender);
        if (command?.CanExecute(null) == true)
            command.Execute(null);
    }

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
