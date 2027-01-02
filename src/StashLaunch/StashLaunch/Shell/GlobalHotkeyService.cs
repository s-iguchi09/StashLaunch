using Microsoft.Extensions.Logging;
using R3;
using System.Diagnostics;
using StashLaunch.Shared.Interop;

namespace StashLaunch.Shell;

/// <summary>
/// ホットキーの用途。値は、登録するときの番号に使う。
/// </summary>
public enum HotkeyAction
{
    /// <summary>ウィンドウの表示を切り替える。</summary>
    Toggle = 1,

    /// <summary>エクスプローラーで選んでいる項目を登録する。</summary>
    StashSelection = 2,
}

/// <summary>
/// どのアプリを使っていても効くホットキーを受け取る。
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    /// <summary>通知を受け取るウィンドウ。</summary>
    private readonly ShellMessageWindow _messageWindow;

    /// <summary>ホットキーが押されたことの通知元。</summary>
    private readonly Subject<HotkeyAction> _pressed = new();

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<GlobalHotkeyService> _logger;

    /// <summary>登録できているホットキーの用途。</summary>
    private readonly HashSet<HotkeyAction> _registered = [];

    /// <summary>
    /// 通知を受け取るウィンドウを指定して初期化する。
    /// </summary>
    /// <param name="messageWindow">通知を受け取るウィンドウ。</param>
    /// <param name="logger">ログの出力先。</param>
    public GlobalHotkeyService(ShellMessageWindow messageWindow, ILogger<GlobalHotkeyService> logger)
    {
        _messageWindow = messageWindow;
        _logger = logger;
        _messageWindow.AddHook(OnMessage);
    }

    /// <summary>ホットキーが押された。押されたホットキーの用途を流す。</summary>
    public Observable<HotkeyAction> Pressed => _pressed;

    /// <summary>
    /// ホットキーを登録する。同じ用途で登録済みのものは置き換える。
    /// </summary>
    /// <param name="action">用途。</param>
    /// <param name="gesture">登録するホットキー。</param>
    /// <returns>登録できたら <see langword="true"/>。ほかのアプリが使っているときなどは <see langword="false"/>。</returns>
    public bool Register(HotkeyAction action, HotkeyGesture gesture)
    {
        Unregister(action);

        // ModifierKeys の値は RegisterHotKey の修飾キーの値と同じ
        if (!User32.RegisterHotKey(
            _messageWindow.Handle,
            (int)action,
            (uint)gesture.Modifiers | User32.MOD_NOREPEAT,
            gesture.VirtualKey))
            return false;

        _registered.Add(action);
        return true;
    }

    /// <summary>
    /// 登録を解除する。登録していなければ何もしない。
    /// </summary>
    /// <param name="action">用途。</param>
    public void Unregister(HotkeyAction action)
    {
        if (_registered.Remove(action))
            User32.UnregisterHotKey(_messageWindow.Handle, (int)action);
    }

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="window">ウィンドウのハンドル。</param>
    /// <param name="message">メッセージの番号。</param>
    /// <param name="wParam">追加の情報。</param>
    /// <param name="lParam">追加の情報。</param>
    /// <param name="handled">処理したかどうか。</param>
    /// <returns>メッセージの戻り値。</returns>
    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == User32.WM_HOTKEY && _registered.Contains((HotkeyAction)wParam))
        {
            handled = true;
            _logger.LogDebug("ホットキーを受信 時刻={Timestamp} 用途={Action}", Stopwatch.GetTimestamp(), (HotkeyAction)wParam);
            _pressed.OnNext((HotkeyAction)wParam);
        }

        return 0;
    }

    /// <summary>
    /// 登録を解除する。
    /// </summary>
    public void Dispose()
    {
        foreach (var action in _registered.ToList())
            Unregister(action);
        _pressed.Dispose();
    }
}
