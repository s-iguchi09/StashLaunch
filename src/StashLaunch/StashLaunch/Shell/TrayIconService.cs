using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;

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

    /// <summary>「表示」の番号。</summary>
    private const int ShowMenuId = 1;

    /// <summary>「終了」の番号。</summary>
    private const int ExitMenuId = 2;

    /// <summary>「右クリックメニューに表示」の番号。</summary>
    private const int ContextMenuMenuId = 3;

    /// <summary>「設定」の番号。</summary>
    private const int SettingsMenuId = 4;

    /// <summary>エクスプローラーが起動し直したことを知らせるメッセージの番号。</summary>
    private static readonly uint TaskbarCreatedMessage = User32.RegisterWindowMessageW("TaskbarCreated");

    /// <summary>通知を受け取る窓。</summary>
    private readonly ShellMessageWindow _messageWindow;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<TrayIconService> _logger;

    /// <summary>「表示」が選ばれたことの通知元。</summary>
    private readonly Subject<Unit> _showRequested = new();

    /// <summary>「終了」が選ばれたことの通知元。</summary>
    private readonly Subject<Unit> _exitRequested = new();

    /// <summary>「右クリックメニューに表示」が選ばれたことの通知元。</summary>
    private readonly Subject<Unit> _contextMenuToggleRequested = new();

    /// <summary>「設定」が選ばれたことの通知元。</summary>
    private readonly Subject<Unit> _settingsRequested = new();

    /// <summary>アイコン。読み込む前は 0。</summary>
    private nint _icon;

    /// <summary>アイコンが無いために出せなかったお知らせ。アイコンを置けたときに出し直す。</summary>
    private readonly List<(string Title, string Text, uint Kind)> _pendingNotices = [];

    /// <summary>
    /// 通知を受け取る窓を指定して初期化する。
    /// </summary>
    /// <param name="messageWindow">通知を受け取る窓。</param>
    /// <param name="logger">ログの出力先。</param>
    public TrayIconService(ShellMessageWindow messageWindow, ILogger<TrayIconService> logger)
    {
        _messageWindow = messageWindow;
        _logger = logger;
        _messageWindow.AddHook(OnMessage);
    }

    /// <summary>窓の表示が選ばれた。</summary>
    public Observable<Unit> ShowRequested => _showRequested;

    /// <summary>アプリの終了が選ばれた。</summary>
    public Observable<Unit> ExitRequested => _exitRequested;

    /// <summary>右クリックメニューの表示の切り替えが選ばれた。</summary>
    public Observable<Unit> ContextMenuToggleRequested => _contextMenuToggleRequested;

    /// <summary>設定の窓を開くことが選ばれた。</summary>
    public Observable<Unit> SettingsRequested => _settingsRequested;

    /// <summary>メニューに示す、右クリックメニューの状態。UI スレッドで読み書きする。</summary>
    public Features.ContextMenu.ContextMenuState ContextMenuState { get; set; } = Features.ContextMenu.ContextMenuState.Unavailable;

    /// <summary>
    /// アイコンをトレイに置く。
    /// </summary>
    public void Add()
    {
        if (_icon == 0)
            _icon = LoadApplicationIcon();

        var data = CreateData(Shell32.NIF_MESSAGE | Shell32.NIF_ICON | Shell32.NIF_TIP | Shell32.NIF_SHOWTIP);
        data.CallbackMessage = CallbackMessage;
        data.Icon = _icon;
        data.Tip = "StashLaunch";
        if (!Shell32.Shell_NotifyIconW(Shell32.NIM_ADD, ref data))
        {
            // サインイン直後などでタスクバーがまだ無いときは、TaskbarCreated が届いたときに置き直す
            _logger.LogWarning("トレイにアイコンを置けませんでした。");
            return;
        }

        data.Version = Shell32.NOTIFYICON_VERSION_4;
        Shell32.Shell_NotifyIconW(Shell32.NIM_SETVERSION, ref data);

        // タスクバーの用意ができる前に出せなかったお知らせを、ここで出し直す
        var pending = _pendingNotices.ToArray();
        _pendingNotices.Clear();
        foreach (var (title, text, kind) in pending)
            Show(title, text, kind);
    }

    /// <summary>
    /// 利用者に注意を促すお知らせを出す。
    /// </summary>
    /// <param name="title">見出し(63文字まで)。</param>
    /// <param name="text">本文(255文字まで)。</param>
    public void ShowWarning(string title, string text) => Show(title, text, Shell32.NIIF_WARNING);

    /// <summary>
    /// 操作の結果を知らせるお知らせを出す。
    /// </summary>
    /// <param name="title">見出し(63文字まで)。</param>
    /// <param name="text">本文(255文字まで)。</param>
    public void ShowInfo(string title, string text) => Show(title, text, Shell32.NIIF_INFO);

    /// <summary>
    /// お知らせを出す。
    /// </summary>
    /// <param name="title">見出し(63文字まで)。</param>
    /// <param name="text">本文(255文字まで)。</param>
    /// <param name="kind">お知らせのアイコンの種類。</param>
    private void Show(string title, string text, uint kind)
    {
        var data = CreateData(Shell32.NIF_INFO);
        data.InfoTitle = Truncate(title, 63);
        data.Info = Truncate(text, 255);
        data.InfoFlags = kind;
        if (!Shell32.Shell_NotifyIconW(Shell32.NIM_MODIFY, ref data))
        {
            // アイコンがまだ無いときは、置けたときに出し直す
            _logger.LogWarning("お知らせを出せませんでした。アイコンを置けたら出し直します。見出し: {Title}", title);
            _pendingNotices.Add((title, text, kind));
        }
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
    /// 実行ファイルに埋め込まれたアイコンを、トレイの大きさで読み込む。
    /// </summary>
    /// <returns>アイコンのハンドル。</returns>
    private static nint LoadApplicationIcon()
    {
        const int applicationIconId = 32512; // コンパイラーが ApplicationIcon に付ける番号
        const uint imageIcon = 1;
        const int smallIconWidth = 49;
        const int smallIconHeight = 50;
        return User32.LoadImageW(
            User32.GetModuleHandleW(null),
            applicationIconId,
            imageIcon,
            User32.GetSystemMetrics(smallIconWidth),
            User32.GetSystemMetrics(smallIconHeight),
            0);
    }

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="window">窓のハンドル。</param>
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
                _showRequested.OnNext(Unit.Default);
                break;
            case User32.WM_CONTEXTMENU:
                ShowMenu((short)((long)wParam & 0xFFFF), (short)(((long)wParam >> 16) & 0xFFFF));
                break;
        }

        return 0;
    }

    /// <summary>
    /// メニューを出し、選ばれた項目を通知する。
    /// </summary>
    /// <param name="x">出す位置(横)。</param>
    /// <param name="y">出す位置(縦)。</param>
    private void ShowMenu(int x, int y)
    {
        var menu = User32.CreatePopupMenu();
        User32.AppendMenuW(menu, 0, ShowMenuId, "表示");
        var contextMenuFlags = ContextMenuState switch
        {
            Features.ContextMenu.ContextMenuState.Enabled => User32.MF_CHECKED,
            Features.ContextMenu.ContextMenuState.Unavailable => User32.MF_GRAYED,
            _ => 0u,
        };
        User32.AppendMenuW(menu, contextMenuFlags, ContextMenuMenuId, "右クリックメニューに表示");
        User32.AppendMenuW(menu, 0, SettingsMenuId, "設定");
        User32.AppendMenuW(menu, User32.MF_SEPARATOR, 0, string.Empty);
        User32.AppendMenuW(menu, 0, ExitMenuId, "終了");

        // 前面に出しておかないと、メニューの外をクリックしても閉じない
        User32.SetForegroundWindow(_messageWindow.Handle);
        var selected = User32.TrackPopupMenuEx(menu, User32.TPM_RETURNCMD | User32.TPM_RIGHTBUTTON, x, y, _messageWindow.Handle, 0);
        User32.DestroyMenu(menu);

        // 次にメニューを出したとき、すぐ閉じないよう、空のメッセージを送っておく(TrackPopupMenu の文書の手順)
        User32.PostMessageW(_messageWindow.Handle, User32.WM_NULL, 0, 0);
        _logger.LogDebug("トレイのメニュー 選んだ項目={Selected}", selected);

        if (selected == ShowMenuId)
            _showRequested.OnNext(Unit.Default);
        else if (selected == ExitMenuId)
            _exitRequested.OnNext(Unit.Default);
        else if (selected == ContextMenuMenuId)
            _contextMenuToggleRequested.OnNext(Unit.Default);
        else if (selected == SettingsMenuId)
            _settingsRequested.OnNext(Unit.Default);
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
        _icon = 0;
        _showRequested.Dispose();
        _exitRequested.Dispose();
        _contextMenuToggleRequested.Dispose();
        _settingsRequested.Dispose();
    }
}
