using StashLaunch.Shared.Interop;
using System.Windows.Interop;

namespace StashLaunch.Shell;

/// <summary>
/// ホットキー、トレイ、2つ目の起動の通知を受け取る、表示されないウィンドウ。
/// </summary>
public sealed class ShellMessageWindow : IDisposable
{
    /// <summary>ウィンドウの実体。</summary>
    private readonly HwndSource _source;

    /// <summary>
    /// ウィンドウを作る。エクスプローラーの再起動の通知も届くよう、メッセージ専用ではない普通のウィンドウにする。
    /// </summary>
    /// <param name="title">ウィンドウのタイトル。ほかのプロセスがこのウィンドウを探すときに使う。</param>
    public ShellMessageWindow(string title)
    {
        _source = new HwndSource(new HwndSourceParameters(title) { Width = 0, Height = 0, WindowStyle = 0 });
    }

    /// <summary>ウィンドウのハンドル。</summary>
    public nint Handle => _source.Handle;

    /// <summary>
    /// メッセージを受け取る処理を足す。
    /// </summary>
    /// <param name="hook">受け取る処理。</param>
    public void AddHook(HwndSourceHook hook) => _source.AddHook(hook);

    /// <summary>
    /// ほかのプロセスが、このウィンドウをタイトルで見つけられないようにする。ウィンドウは使い続けられる。
    /// </summary>
    public void Hide() => User32.SetWindowTextW(Handle, string.Empty);

    /// <summary>
    /// ウィンドウを破棄する。
    /// </summary>
    public void Dispose() => _source.Dispose();
}
