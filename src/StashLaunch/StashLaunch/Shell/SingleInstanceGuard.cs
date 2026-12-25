using R3;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using System.Diagnostics;
using System.IO;

namespace StashLaunch.Shell;

/// <summary>
/// 多重起動を防ぐ。2つ目の起動は、1つ目に窓を出すよう頼んで終わる。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    /// <summary>1つ目の起動が受け取れるようになるのを待つ長さ。</summary>
    private static readonly TimeSpan NotifyTimeout = TimeSpan.FromSeconds(5);

    /// <summary>窓を出すよう頼むメッセージの番号。</summary>
    private static readonly uint ShowMessage = User32.RegisterWindowMessageW("StashLaunch.Show");

    /// <summary>1つ目の起動であることを示す目印。プロセスが終わると自動で消える。</summary>
    private readonly Mutex _mutex;

    /// <summary>窓を出すよう頼まれたことの通知元。</summary>
    private readonly Subject<Unit> _showRequested = new();

    /// <summary>
    /// 取得済みの目印から初期化する。
    /// </summary>
    /// <param name="mutex">目印。</param>
    private SingleInstanceGuard(Mutex mutex) => _mutex = mutex;

    /// <summary>2つ目の起動から、窓を出すよう頼まれた。</summary>
    public Observable<Unit> ShowRequested => _showRequested;

    /// <summary>
    /// 1つ目の起動かどうかを調べ、そうなら目印を取る。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>1つ目の起動なら目印。すでに起動しているときは <see langword="null"/>。</returns>
    public static SingleInstanceGuard? TryAcquire(AppPaths paths)
    {
        var mutex = new Mutex(initiallyOwned: false, $@"Local\{paths.InstanceName}", out var createdNew);
        if (createdNew)
            return new(mutex);

        mutex.Dispose();
        return null;
    }

    /// <summary>
    /// 通知を受け取る窓のタイトルを返す。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>窓のタイトル。</returns>
    public static string GetMessageWindowTitle(AppPaths paths) => $"{paths.InstanceName}.MessageWindow";

    /// <summary>
    /// 1つ目の起動に、窓を出すよう頼む。1つ目が起動の途中なら、受け取れるようになるまで待つ。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>頼めたら <see langword="true"/>。</returns>
    public static bool RequestShow(AppPaths paths)
    {
        var window = WaitForWindow(paths, out var processId);
        if (window == 0)
            return false;

        // いま前面に出る権利を持つのはこのプロセスなので、1つ目に譲る
        User32.AllowSetForegroundWindow(processId);
        return User32.PostMessageW(window, ShowMessage, 0, 0);
    }

    /// <summary>
    /// 1つ目の起動が通知を受け取れる状態かを調べる。1つ目が起動の途中なら、受け取れるようになるまで待つ。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>受け取れる状態なら <see langword="true"/>。終わりかけているときなどは <see langword="false"/>。</returns>
    public static bool IsRunning(AppPaths paths) => WaitForWindow(paths, out _) != 0;

    /// <summary>
    /// 1つ目の起動の、通知を受け取る窓ができるのを待つ。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="processId">見つけた窓のプロセス ID。</param>
    /// <returns>見つけた窓。待っても無ければ 0。</returns>
    private static nint WaitForWindow(AppPaths paths, out uint processId)
    {
        var title = GetMessageWindowTitle(paths);
        var started = Stopwatch.GetTimestamp();
        do
        {
            var window = FindOwnWindow(title, out processId);
            if (window != 0)
                return window;

            Thread.Sleep(50);
        }
        while (Stopwatch.GetElapsedTime(started) < NotifyTimeout);

        processId = 0;
        return 0;
    }

    /// <summary>
    /// 指定のタイトルの窓のうち、同じ名前の実行ファイルから起動したプロセスのものを探す。
    /// 別のアプリが同じタイトルの窓を作っていても、前面に出る権利をそのアプリへ渡さないため。
    /// 置き場所の違う StashLaunch.exe(更新の前後など)どうしでも頼めるよう、フォルダーまでは比べない。
    /// </summary>
    /// <param name="title">窓のタイトル。</param>
    /// <param name="processId">見つけた窓のプロセス ID。</param>
    /// <returns>見つけた窓。無ければ 0。</returns>
    private static nint FindOwnWindow(string title, out uint processId)
    {
        var ownName = Path.GetFileName(Environment.ProcessPath);
        for (var window = User32.FindWindowExW(0, 0, null, title); window != 0; window = User32.FindWindowExW(0, window, null, title))
        {
            User32.GetWindowThreadProcessId(window, out processId);
            try
            {
                using var process = Process.GetProcessById((int)processId);
                if (string.Equals(Path.GetFileName(process.MainModule?.FileName), ownName, StringComparison.OrdinalIgnoreCase))
                    return window;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 調べている間に終了したか、中を見られないプロセスは、対象にしない
            }
        }

        processId = 0;
        return 0;
    }

    /// <summary>
    /// 2つ目の起動からの通知を受け取り始める。
    /// </summary>
    /// <param name="messageWindow">通知を受け取る窓。</param>
    public void Listen(ShellMessageWindow messageWindow) => messageWindow.AddHook(OnMessage);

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
        if ((uint)message == ShowMessage)
        {
            handled = true;
            _showRequested.OnNext(Unit.Default);
        }

        return 0;
    }

    /// <summary>
    /// 目印だけを手放し、次の起動が1つ目になれるようにする。
    /// </summary>
    public void Release() => _mutex.Dispose();

    /// <summary>
    /// 目印を手放す。
    /// </summary>
    public void Dispose()
    {
        _showRequested.Dispose();
        _mutex.Dispose();
    }
}
