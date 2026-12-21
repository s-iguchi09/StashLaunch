using Microsoft.Extensions.Logging;
using R3;
using System.Diagnostics;
using StashLaunch.Shared.Interop;

namespace StashLaunch.Shell;

/// <summary>
/// どのアプリを使っていても効くホットキーを受け取る。
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    /// <summary>窓を出し入れするホットキーの番号。</summary>
    private const int ToggleHotkeyId = 1;

    /// <summary>通知を受け取る窓。</summary>
    private readonly ShellMessageWindow _messageWindow;

    /// <summary>ホットキーが押されたことの通知元。</summary>
    private readonly Subject<Unit> _pressed = new();

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<GlobalHotkeyService> _logger;

    /// <summary>登録できているかどうか。</summary>
    private bool _isRegistered;

    /// <summary>
    /// 通知を受け取る窓を指定して初期化する。
    /// </summary>
    /// <param name="messageWindow">通知を受け取る窓。</param>
    /// <param name="logger">ログの出力先。</param>
    public GlobalHotkeyService(ShellMessageWindow messageWindow, ILogger<GlobalHotkeyService> logger)
    {
        _messageWindow = messageWindow;
        _logger = logger;
        _messageWindow.AddHook(OnMessage);
    }

    /// <summary>ホットキーが押された。</summary>
    public Observable<Unit> Pressed => _pressed;

    /// <summary>
    /// ホットキーを登録する。登録済みのものは置き換える。
    /// </summary>
    /// <param name="gesture">登録するホットキー。</param>
    /// <returns>登録できたら <see langword="true"/>。ほかのアプリが使っているときなどは <see langword="false"/>。</returns>
    public bool Register(HotkeyGesture gesture)
    {
        Unregister();

        // ModifierKeys の値は RegisterHotKey の修飾キーの値と同じ
        _isRegistered = User32.RegisterHotKey(
            _messageWindow.Handle,
            ToggleHotkeyId,
            (uint)gesture.Modifiers | User32.MOD_NOREPEAT,
            gesture.VirtualKey);
        return _isRegistered;
    }

    /// <summary>
    /// 登録を解除する。
    /// </summary>
    private void Unregister()
    {
        if (_isRegistered)
            User32.UnregisterHotKey(_messageWindow.Handle, ToggleHotkeyId);
        _isRegistered = false;
    }

    /// <summary>
    /// メッセージを処理する。
    /// </summary>
    /// <param name="window">窓のハンドル。</param>
    /// <param name="message">メッセージの番号。</param>
    /// <param name="wParam">追加の情報。</param>
    /// <param name="lParam">追加の情報。</param>
    /// <param name="handled">処理したかどうか。</param>
    /// <returns>メッセージの戻り値。</returns>
    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == User32.WM_HOTKEY && wParam == ToggleHotkeyId)
        {
            handled = true;
            _logger.LogDebug("ホットキーを受信 時刻={Timestamp}", Stopwatch.GetTimestamp());
            _pressed.OnNext(Unit.Default);
        }

        return 0;
    }

    /// <summary>
    /// 登録を解除する。
    /// </summary>
    public void Dispose()
    {
        Unregister();
        _pressed.Dispose();
    }
}
