using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// グリッドへのドラッグ＆ドロップを受け付け、落とす先のマスと落とした内容をコマンドへ渡す添付プロパティ。
/// </summary>
public static class StashDropBehavior
{
    /// <summary>グリッドの中で項目を動かすときのデータ形式。外のアプリにはファイルとして渡らない。</summary>
    public const string ItemFormat = "StashLaunch.Item";

    /// <summary>
    /// このアプリのグリッドから今ドラッグしている項目の ID。ドラッグしていなければ <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 専用の形式は、ほかのアプリもまねて作れる。このアプリで始めたドラッグのときだけ並べ替えとして受け取るために使う。
    /// UI スレッドだけで読み書きする。
    /// </remarks>
    internal static long? DraggingItemId { get; set; }

    /// <summary>ブラウザが URL を渡すときのデータ形式。</summary>
    internal const string UrlFormat = "UniformResourceLocatorW";

    /// <summary>落としたときに <see cref="StashDrop"/> を受け取るコマンド。</summary>
    public static readonly DependencyProperty DropCommandProperty = DependencyProperty.RegisterAttached(
        "DropCommand", typeof(ICommand), typeof(StashDropBehavior), new PropertyMetadata(null, OnDropCommandChanged));

    /// <summary>落とす先のマスが変わったときに、マスの位置(外れたら -1)を受け取るコマンド。</summary>
    public static readonly DependencyProperty DragOverCommandProperty = DependencyProperty.RegisterAttached(
        "DragOverCommand", typeof(ICommand), typeof(StashDropBehavior), new PropertyMetadata(null));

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
    /// コマンドが設定されたら、ドラッグのイベントを受け取り始める。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">変更の内容。</param>
    private static void OnDropCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not UIElement element)
            return;

        element.DragEnter -= OnDragOver;
        element.DragOver -= OnDragOver;
        element.DragLeave -= OnDragLeave;
        element.Drop -= OnDrop;
        element.AllowDrop = e.NewValue is not null;
        if (e.NewValue is null)
            return;

        element.DragEnter += OnDragOver;
        element.DragOver += OnDragOver;
        element.DragLeave += OnDragLeave;
        element.Drop += OnDrop;
    }

    /// <summary>
    /// 受け付けられるデータなら、落とす先のマスを知らせる。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">ドラッグの内容。</param>
    private static void OnDragOver(object sender, DragEventArgs e)
    {
        var element = (UIElement)sender;
        var effect = GetEffect(e.Data);
        e.Effects = effect;
        e.Handled = true;
        Execute(GetDragOverCommand(element), effect == DragDropEffects.None ? -1 : FindIndex(element, e));
    }

    /// <summary>
    /// グリッドの外へ出たら、落とす先の強調を消す。中のマスの間を動いたときにも届くので、位置で確かめる。
    /// </summary>
    /// <param name="sender">対象の要素。</param>
    /// <param name="e">ドラッグの内容。</param>
    private static void OnDragLeave(object sender, DragEventArgs e)
    {
        var element = (FrameworkElement)sender;
        var point = e.GetPosition(element);
        if (point.X < 0 || point.Y < 0 || point.X >= element.ActualWidth || point.Y >= element.ActualHeight)
            Execute(GetDragOverCommand(element), -1);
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
        var index = FindIndex(element, e);
        Execute(GetDragOverCommand(element), -1);
        if (index < 0)
            return;

        if (IsOwnDrag(e.Data) && DraggingItemId is { } id)
        {
            e.Effects = DragDropEffects.Move;
            Execute(GetDropCommand(element), new StashDrop(index, [], id));
            return;
        }

        var targets = ReadTargets(e.Data);
        e.Effects = targets.Count > 0 ? DragDropEffects.Link : DragDropEffects.None;
        // 登録できるものが無くても渡す。ドラッグ中は中身を確かめていないので、ここで初めて分かり、案内を出すため
        Execute(GetDropCommand(element), new StashDrop(index, targets, null));
    }

    /// <summary>
    /// データの種類から、カーソルに出す効果を決める。外から来たものは、元のファイルを動かさないよう「リンク」にする。
    /// </summary>
    /// <remarks>
    /// ドラッグ中に何度も呼ばれるので、形式の有無だけを見て、中身は読まない。
    /// 中身はドラッグ元のアプリから取り寄せるため、応答が遅いと UI スレッドが止まる。文字列が URL かどうかは、落としたときに確かめる。
    /// </remarks>
    /// <param name="data">ドラッグのデータ。</param>
    /// <returns>効果。</returns>
    internal static DragDropEffects GetEffect(IDataObject data)
    {
        if (IsOwnDrag(data))
            return DragDropEffects.Move;
        if (data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(UrlFormat) || data.GetDataPresent(DataFormats.UnicodeText))
            return DragDropEffects.Link;
        return DragDropEffects.None;
    }

    /// <summary>
    /// このアプリのグリッドで始めたドラッグかを調べる。形式があるだけでは、ほかのアプリがまねたものと見分けられないので、
    /// 今ドラッグしている項目があるかも確かめる。
    /// </summary>
    /// <param name="data">ドラッグのデータ。</param>
    /// <returns>このアプリで始めたドラッグなら <see langword="true"/>。</returns>
    internal static bool IsOwnDrag(IDataObject data) =>
        DraggingItemId is { } id
        && data.GetDataPresent(ItemFormat)
        && data.GetData(ItemFormat) is string text
        && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// 外から落としたファイル、フォルダ、URL を読む。
    /// </summary>
    /// <param name="data">ドラッグのデータ。</param>
    /// <returns>パスか URL の一覧。</returns>
    internal static IReadOnlyList<string> ReadTargets(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            return files;

        // ブラウザのアドレスバーからは、URL が UTF-16 の文字列で、末尾に NUL 付きで届く
        if (data.GetData(UrlFormat) is MemoryStream stream)
        {
            // http か https のときだけ受け取る。ほかの形(ファイルの場所など)を通すと、登録の側でパスとして扱われるため
            var url = Encoding.Unicode.GetString(stream.ToArray()).TrimEnd('\0').Trim();
            if (IsWebUrl(url))
                return [url];
        }

        return TryReadUrlText(data, out var text) ? [text] : [];
    }

    /// <summary>
    /// 文字列のデータが http か https の URL なら読む。
    /// </summary>
    /// <param name="data">ドラッグのデータ。</param>
    /// <param name="url">URL。</param>
    /// <returns>URL なら <see langword="true"/>。</returns>
    private static bool TryReadUrlText(IDataObject data, out string url)
    {
        url = (data.GetData(DataFormats.UnicodeText) as string)?.Trim() ?? string.Empty;
        return IsWebUrl(url);
    }

    /// <summary>
    /// 文字列が http か https の URL かを調べる。
    /// <see cref="Uri"/> は途中の空白や改行も受け入れるので、URL で始まる文章を通さないよう、空白を含むものは除く。
    /// </summary>
    /// <param name="text">調べる文字列。</param>
    /// <returns>http か https の URL なら <see langword="true"/>。</returns>
    internal static bool IsWebUrl(string text) =>
        !text.Any(char.IsWhiteSpace) && Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    /// <summary>
    /// カーソルの下にあるマスの位置を求める。マスの間の隙間なら -1。
    /// </summary>
    /// <param name="element">グリッド。</param>
    /// <param name="e">ドラッグの内容。</param>
    /// <returns>マスの位置。</returns>
    private static int FindIndex(UIElement element, DragEventArgs e)
    {
        var hit = element.InputHitTest(e.GetPosition(element)) as DependencyObject;
        while (hit is not null && hit != element)
        {
            if (hit is FrameworkElement { DataContext: StashTileViewModel tile })
                return tile.Index;
            hit = VisualTreeHelper.GetParent(hit);
        }

        return -1;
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
