using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;
using System.Windows.Controls.Primitives;

namespace StashLaunch.Shell;

/// <summary>
/// 通知領域(トレイ)のアイコン、メニュー、お知らせ。
/// </summary>
public sealed class TrayIconService : IDisposable
{
    /// <summary>アイコンの番号。</summary>
    private const uint IconId = 1;

    /// <summary>アイコンの操作を知らせるメッセージの番号。</summary>
    private const int CallbackMessage = User32.WM_APP + 1;

    /// <summary>エクスプローラーが起動し直したことを知らせるメッセージの番号。</summary>
    private static readonly uint TaskbarCreatedMessage = User32.RegisterWindowMessageW("TaskbarCreated");

    /// <summary>通知を受け取るウィンドウ。</summary>
    private readonly ShellMessageWindow _messageWindow;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<TrayIconService> _logger;

    /// <summary>メニューの ViewModel。</summary>
    private readonly TrayMenuViewModel _menuViewModel;

    /// <summary>アイコン。読み込む前は 0。</summary>
    private nint _icon;

    /// <summary>お知らせに付ける大きいアイコン。読み込む前は 0。</summary>
    private nint _noticeIcon;

    /// <summary>アイコンがないために出せなかったお知らせ。アイコンを置けたときに出し直す。</summary>
    private readonly List<(string Title, string Text)> _pendingNotices = [];

    /// <summary>
    /// 通知を受け取るウィンドウとメニューの ViewModel を指定して初期化する。
    /// </summary>
    /// <param name="messageWindow">通知を受け取るウィンドウ。</param>
    /// <param name="menuViewModel">メニューの ViewModel。</param>
    /// <param name="logger">ログの出力先。</param>
    public TrayIconService(ShellMessageWindow messageWindow, TrayMenuViewModel menuViewModel, ILogger<TrayIconService> logger)
    {
        _messageWindow = messageWindow;
        _menuViewModel = menuViewModel;
        _logger = logger;
        _messageWindow.AddHook(OnMessage);
    }

    /// <summary>
    /// アイコンをトレイに置く。
    /// </summary>
    public void Add()
    {
        if (_icon == 0)
            _icon = LoadApplicationIcon(large: false);
        if (_noticeIcon == 0)
            _noticeIcon = LoadApplicationIcon(large: true);

        var data = CreateData(Shell32.NIF_MESSAGE | Shell32.NIF_ICON | Shell32.NIF_TIP | Shell32.NIF_SHOWTIP);
        data.CallbackMessage = CallbackMessage;
        data.Icon = _icon;
        data.Tip = "StashLaunch";
        if (!Shell32.Shell_NotifyIconW(Shell32.NIM_ADD, ref data))
        {
            // サインイン直後などでタスクバーがまだないときは、TaskbarCreated が届いたときに置き直す
            _logger.LogWarning("タスクバーの右端にアイコンを置けませんでした。");
            return;
        }

        data.Version = Shell32.NOTIFYICON_VERSION_4;
        Shell32.Shell_NotifyIconW(Shell32.NIM_SETVERSION, ref data);

        // タスクバーの用意ができる前に出せなかったお知らせを、ここで出し直す
        var pending = _pendingNotices.ToArray();
        _pendingNotices.Clear();
        foreach (var (title, text) in pending)
            Show(title, text);
    }

    /// <summary>
    /// 利用者に注意を促すお知らせを出す。
    /// </summary>
    /// <param name="title">見出し(63文字まで)。</param>
    /// <param name="text">本文(255文字まで)。</param>
    public void ShowWarning(string title, string text) => Show(title, text);

    /// <summary>
    /// 操作の結果を知らせるお知らせを出す。
    /// </summary>
    /// <param name="title">見出し(63文字まで)。</param>
    /// <param name="text">本文(255文字まで)。</param>
    public void ShowInfo(string title, string text) => Show(title, text);

    /// <summary>
    /// お知らせを、本体のアイコンを付けて出す。
    /// </summary>
    /// <param name="title">見出し(63文字まで)。</param>
    /// <param name="text">本文(255文字まで)。</param>
    private void Show(string title, string text)
    {
        var data = CreateData(Shell32.NIF_INFO);
        data.InfoTitle = Truncate(title, 63);
        data.Info = Truncate(text, 255);
        data.InfoFlags = Shell32.NIIF_USER | Shell32.NIIF_LARGE_ICON;
        data.BalloonIcon = _noticeIcon;
        if (Shell32.Shell_NotifyIconW(Shell32.NIM_MODIFY, ref data))
            return;

        // 渡したアイコンが、Windows が求める大きさより小さいと、お知らせごと断られる。大きいアイコンを渡さずに、もう一度出す
        data.InfoFlags = Shell32.NIIF_USER;
        data.BalloonIcon = 0;
        if (Shell32.Shell_NotifyIconW(Shell32.NIM_MODIFY, ref data))
            return;

        // アイコンがまだないときは、置けたときに出し直す
        _logger.LogWarning("お知らせを出せませんでした。アイコンを置けたら出し直します。見出し: {Title}", title);
        _pendingNotices.Add((title, text));
    }

    /// <summary>
    /// 文字列を、お知らせに収まる長さに切り詰める。
    /// </summary>
    /// <param name="text">文字列。</param>
    /// <param name="maxLength">長さの上限。</param>
    /// <returns>切り詰めた文字列。</returns>
    private static string Truncate(string text, int maxLength)
    {
        if (text.Length <= maxLength)
            return text;

        // サロゲートペアの途中で切ると、壊れた文字が表示されるので、その手前で切る
        var length = maxLength - 1;
        if (char.IsHighSurrogate(text[length - 1]))
            length--;
        return string.Concat(text.AsSpan(0, length), "…");
    }

    /// <summary>
    /// このアイコンを指す情報を作る。
    /// </summary>
    /// <param name="flags">有効にする項目。</param>
    /// <returns>アイコンの情報。</returns>
    private NotifyIconData CreateData(uint flags) => new()
    {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = _messageWindow.Handle,
        Id = IconId,
        Flags = flags,
        Tip = string.Empty,
        Info = string.Empty,
        InfoTitle = string.Empty,
    };

    /// <summary>
    /// 実行ファイルに埋め込まれたアイコンを読み込む。
    /// </summary>
    /// <param name="large">お知らせに付ける大きいサイズなら <see langword="true"/>、トレイの大きさなら <see langword="false"/>。</param>
    /// <returns>アイコンのハンドル。</returns>
    private static nint LoadApplicationIcon(bool large)
    {
        const int applicationIconId = 32512; // コンパイラーが ApplicationIcon に付ける番号
        const uint imageIcon = 1;
        const int largeIconWidth = 11;
        const int largeIconHeight = 12;
        const int smallIconWidth = 49;
        const int smallIconHeight = 50;
        return User32.LoadImageW(
            User32.GetModuleHandleW(null),
            applicationIconId,
            imageIcon,
            User32.GetSystemMetrics(large ? largeIconWidth : smallIconWidth),
            User32.GetSystemMetrics(large ? largeIconHeight : smallIconHeight),
            0);
    }

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    /// <param name="message">メッセージの番号。</param>
    /// <param name="wParam">追加の情報。トレイの通知ではカーソルの座標。</param>
    /// <param name="lParam">追加の情報。トレイの通知では操作の種類。</param>
    /// <param name="handled">処理したかどうか。</param>
    /// <returns>メッセージの戻り値。</returns>
    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if ((uint)message == TaskbarCreatedMessage)
        {
            Add();
            return 0;
        }

        if (message != CallbackMessage)
            return 0;

        handled = true;
        switch ((int)lParam & 0xFFFF)
        {
            case Shell32.NIN_SELECT:
            case Shell32.NIN_KEYSELECT:
                _menuViewModel.ShowCommand.Execute(Unit.Default);
                break;
            case User32.WM_CONTEXTMENU:
                ShowMenu((short)((long)wParam & 0xFFFF), (short)(((long)wParam >> 16) & 0xFFFF));
                break;
        }

        return 0;
    }

    /// <summary>
    /// メニューを出す。
    /// </summary>
    /// <param name="x">出す位置(横)。物理ピクセル。</param>
    /// <param name="y">出す位置(縦)。物理ピクセル。</param>
    private void ShowMenu(int x, int y)
    {
        // 出すことは少ないので、持ち続けずに毎回作る
        var menu = new TrayMenu { DataContext = _menuViewModel };

        // キーで開いたときはカーソルが離れているので、カーソルではなく、渡された位置に出す
        var scale = GetPrimaryMonitorScale();
        menu.Placement = PlacementMode.AbsolutePoint;
        menu.HorizontalOffset = x / scale;
        menu.VerticalOffset = y / scale;

        // 前面に出しておかないと、メニューの外をクリックしても閉じない。
        // 出した後にメニューのウィンドウを前面に出すと、メニューがすぐ閉じるので、出す前に、通知を受け取るウィンドウを前面に出す
        User32.SetForegroundWindow(_messageWindow.Handle);
        menu.IsOpen = true;
    }

    /// <summary>
    /// 主画面の、今の表示倍率を調べる。
    /// </summary>
    /// <remarks>
    /// まだ出していないメニューの位置には、WPF が主画面の今の倍率を掛ける。
    /// <see cref="System.Windows.Media.VisualTreeHelper.GetDpi"/> は起動したときの倍率を返すので、途中で変えられると食い違う。
    /// </remarks>
    /// <returns>表示倍率。調べられなければ 1。</returns>
    private static double GetPrimaryMonitorScale()
    {
        const double defaultDpi = 96;
        var monitor = User32.MonitorFromPoint(default, User32.MONITOR_DEFAULTTOPRIMARY);
        return User32.GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / defaultDpi : 1;
    }

    /// <summary>
    /// アイコンをトレイから消す。
    /// </summary>
    public void Dispose()
    {
        var data = CreateData(0);
        Shell32.Shell_NotifyIconW(Shell32.NIM_DELETE, ref data);
        if (_icon != 0)
            User32.DestroyIcon(_icon);
        if (_noticeIcon != 0)
            User32.DestroyIcon(_noticeIcon);
        _icon = 0;
        _noticeIcon = 0;
    }
}
