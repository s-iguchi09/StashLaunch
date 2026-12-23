using StashLaunch.Features.StashBoard;
using System.Windows;
using System.Windows.Input;

namespace StashLaunch.Features.Tabs;

/// <summary>
/// タブの見出しのクリック、ダブルクリック、ドラッグ、ドロップを扱う添付プロパティ。
/// クリックで開き、ダブルクリックで名前を変え始め、ドラッグで並べ替え、マスやファイルを落とすとそのタブへ送る。
/// </summary>
public static class TabHeaderBehavior
{
    /// <summary>見出しを動かすときのデータ形式。</summary>
    public const string TabFormat = "StashLaunch.Tab";

    /// <summary>クリックしたときに、タブを受け取るコマンド。</summary>
    public static readonly DependencyProperty SelectCommandProperty = DependencyProperty.RegisterAttached(
        "SelectCommand", typeof(ICommand), typeof(TabHeaderBehavior), new PropertyMetadata(null, OnSelectCommandChanged));

    /// <summary>ダブルクリックしたときに、タブを受け取るコマンド。</summary>
    public static readonly DependencyProperty RenameCommandProperty = DependencyProperty.RegisterAttached(
        "RenameCommand", typeof(ICommand), typeof(TabHeaderBehavior), new PropertyMetadata(null));

    /// <summary>ドラッグ中に、落とす先のタブ(外れたら <see langword="null"/>)を受け取るコマンド。</summary>
    public static readonly DependencyProperty DragOverCommandProperty = DependencyProperty.RegisterAttached(
        "DragOverCommand", typeof(ICommand), typeof(TabHeaderBehavior), new PropertyMetadata(null));

    /// <summary>落としたときに、<see cref="TabDrop"/> を受け取るコマンド。</summary>
    public static readonly DependencyProperty DropCommandProperty = DependencyProperty.RegisterAttached(
        "DropCommand", typeof(ICommand), typeof(TabHeaderBehavior), new PropertyMetadata(null));

    /// <summary>ボタンを押した位置。押していなければ <see langword="null"/>。要素ごとに持つ。</summary>
    private static readonly DependencyProperty PressedPointProperty = DependencyProperty.RegisterAttached(
        "PressedPoint", typeof(Point?), typeof(TabHeaderBehavior), new PropertyMetadata(null));

    /// <summary>今ドラッグしている見出しのタブの ID。ドラッグしていなければ <see langword="null"/>。UI スレッドだけで読み書きする。</summary>
    private static long? _draggingTabId;

    /// <summary>
    /// <see cref="SelectCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetSelectCommand(DependencyObject element) => (ICommand?)element.GetValue(SelectCommandProperty);

    /// <summary>
    /// <see cref="SelectCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetSelectCommand(DependencyObject element, ICommand? value) => element.SetValue(SelectCommandProperty, value);

    /// <summary>
    /// <see cref="RenameCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetRenameCommand(DependencyObject element) => (ICommand?)element.GetValue(RenameCommandProperty);

    /// <summary>
    /// <see cref="RenameCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetRenameCommand(DependencyObject element, ICommand? value) => element.SetValue(RenameCommandProperty, value);

    /// <summary>
    /// <see cref="DragOverCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetDragOverCommand(DependencyObject element) => (ICommand?)element.GetValue(DragOverCommandProperty);

    /// <summary>
    /// <see cref="DragOverCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetDragOverCommand(DependencyObject element, ICommand? value) => element.SetValue(DragOverCommandProperty, value);

    /// <summary>
    /// <see cref="DropCommandProperty"/> を読む。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <returns>コマンド。</returns>
    public static ICommand? GetDropCommand(DependencyObject element) => (ICommand?)element.GetValue(DropCommandProperty);

    /// <summary>
    /// <see cref="DropCommandProperty"/> を設定する。
    /// </summary>
    /// <param name="element">対象の要素。</param>
    /// <param name="value">コマンド。</param>
    public static void SetDropCommand(DependencyObject element, ICommand? value) => element.SetValue(DropCommandProperty, value);

    /// <summary>
    /// コマンドが設定されたら、マウスとドラッグのイベントを受け取り始める。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnSelectCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not UIElement element)
            return;

        element.MouseLeftButtonDown -= OnMouseDown;
        element.MouseMove -= OnMouseMove;
        element.MouseLeftButtonUp -= OnMouseUp;
        element.DragEnter -= OnDragOver;
        element.DragOver -= OnDragOver;
        element.DragLeave -= OnDragLeave;
        element.Drop -= OnDrop;
        element.AllowDrop = e.NewValue is not null;
        if (e.NewValue is null)
            return;

        element.MouseLeftButtonDown += OnMouseDown;
        element.MouseMove += OnMouseMove;
        element.MouseLeftButtonUp += OnMouseUp;
        element.DragEnter += OnDragOver;
        element.DragOver += OnDragOver;
        element.DragLeave += OnDragLeave;
        element.Drop += OnDrop;
    }

    /// <summary>
    /// 押した位置を覚える。ダブルクリックなら名前を変え始める。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">マウスの内容。</param>
    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var element = (UIElement)sender;
        if (GetTab(element) is not { } tab || tab.IsEditing.Value)
            return;

        e.Handled = true;
        if (e.ClickCount == 2)
        {
            element.ClearValue(PressedPointProperty);
            element.ReleaseMouseCapture();
            Execute(GetRenameCommand(element), tab);
            return;
        }

        element.SetValue(PressedPointProperty, e.GetPosition(element));
        element.CaptureMouse();
    }

    /// <summary>
    /// 押したまま少し動かしたら、見出しのドラッグを始める。利用者のタブだけを動かせる。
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
        if (GetTab(element) is not { IsManual: true } tab)
            return;

        var data = new DataObject(TabFormat, tab.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _draggingTabId = tab.Id;
        try
        {
            DragDrop.DoDragDrop(element, data, DragDropEffects.Move);
        }
        finally
        {
            _draggingTabId = null;
        }
    }

    /// <summary>
    /// 押した位置から動かさずに離したら、タブを開く。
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
        if (element.IsMouseOver && GetTab(element) is { } tab)
            Execute(GetSelectCommand(element), tab);
    }

    /// <summary>
    /// 受け付けられるものなら、落とす先のタブを知らせる。利用者のタブにだけ落とせる。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">ドラッグの内容。</param>
    private static void OnDragOver(object sender, DragEventArgs e)
    {
        var element = (UIElement)sender;
        var tab = GetTab(element);
        var effect = tab is { IsManual: true } ? GetEffect(e.Data) : DragDropEffects.None;
        e.Effects = effect;
        e.Handled = true;
        Execute(GetDragOverCommand(element), effect == DragDropEffects.None ? null : tab);
    }

    /// <summary>
    /// 見出しの外へ出たら、落とす先の強調を消す。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">ドラッグの内容。</param>
    private static void OnDragLeave(object sender, DragEventArgs e)
    {
        var element = (FrameworkElement)sender;
        var point = e.GetPosition(element);
        if (point.X < 0 || point.Y < 0 || point.X >= element.ActualWidth || point.Y >= element.ActualHeight)
            Execute(GetDragOverCommand(element), null);
    }

    /// <summary>
    /// 落とした内容をコマンドへ渡す。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">ドラッグの内容。</param>
    private static void OnDrop(object sender, DragEventArgs e)
    {
        var element = (UIElement)sender;
        e.Handled = true;
        Execute(GetDragOverCommand(element), null);
        if (GetTab(element) is not { IsManual: true } tab)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        if (IsOwnTabDrag(e.Data) && _draggingTabId is { } tabId)
        {
            e.Effects = DragDropEffects.Move;
            Execute(GetDropCommand(element), new TabDrop(tab, [], null, tabId));
            return;
        }

        if (StashDropBehavior.IsOwnDrag(e.Data) && StashDropBehavior.DraggingItemId is { } itemId)
        {
            e.Effects = DragDropEffects.Move;
            Execute(GetDropCommand(element), new TabDrop(tab, [], itemId, null));
            return;
        }

        var targets = StashDropBehavior.ReadTargets(e.Data);
        e.Effects = targets.Count > 0 ? DragDropEffects.Link : DragDropEffects.None;
        Execute(GetDropCommand(element), new TabDrop(tab, targets, null, null));
    }

    /// <summary>
    /// データの種類から、カーソルに出す効果を決める。
    /// </summary>
    /// <param name="data">ドラッグのデータ。</param>
    /// <returns>効果。</returns>
    private static DragDropEffects GetEffect(IDataObject data) =>
        IsOwnTabDrag(data) ? DragDropEffects.Move : StashDropBehavior.GetEffect(data);

    /// <summary>
    /// このアプリで始めた見出しのドラッグかを調べる。
    /// </summary>
    /// <param name="data">ドラッグのデータ。</param>
    /// <returns>このアプリで始めた見出しのドラッグなら <see langword="true"/>。</returns>
    private static bool IsOwnTabDrag(IDataObject data) =>
        _draggingTabId is { } id
        && data.GetDataPresent(TabFormat)
        && data.GetData(TabFormat) is string text
        && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// 要素のタブを取り出す。
    /// </summary>
    /// <param name="element">要素。</param>
    /// <returns>タブ。無ければ <see langword="null"/>。</returns>
    private static TabViewModel? GetTab(UIElement element) =>
        element is FrameworkElement { DataContext: TabViewModel tab } ? tab : null;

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
