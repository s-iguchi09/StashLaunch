using R3;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using System.Diagnostics;
using System.IO;

namespace StashLaunch.Shell;

/// <summary>
/// 多重起動を防ぐ。2つ目の起動は、1つ目にウィンドウを開くよう頼んで終わる。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    /// <summary>1つ目の起動が受け取れるようになるか、終わるのを待つ長さ。終わるときの保存の待ちと、サービスを止める時間より長くする。</summary>
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(15);

    /// <summary>ウィンドウを開くよう頼むメッセージの番号。</summary>
    private static readonly uint ShowMessage = User32.RegisterWindowMessageW("StashLaunch.Show");

    /// <summary>1つ目の起動であることを示す目印。プロセスが終わると自動で消える。</summary>
    private readonly Mutex _mutex;

    /// <summary>ウィンドウを開くよう頼まれたことの通知元。</summary>
    private readonly Subject<Unit> _showRequested = new();

    /// <summary>
    /// 取得済みの目印から初期化する。
    /// </summary>
    /// <param name="mutex">目印。</param>
    private SingleInstanceGuard(Mutex mutex) => _mutex = mutex;

    /// <summary>2つ目の起動から、ウィンドウを開くよう頼まれた。</summary>
    public Observable<Unit> ShowRequested => _showRequested;

    /// <summary>
    /// 1つ目の起動かどうかを調べ、そうなら目印を取る。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>1つ目の起動なら目印。すでに起動しているときは <see langword="null"/>。</returns>
    public static SingleInstanceGuard? TryAcquire(AppPaths paths)
    {
        try
        {
            var mutex = new Mutex(initiallyOwned: false, GetMutexName(paths), out var createdNew);
            if (createdNew)
                return new(mutex);

            mutex.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
            // 管理者として起動した本体が先に常駐していると、その目印は開けない。すでに起動しているものとする
        }

        return null;
    }

    /// <summary>
    /// すでに常駐しているかを調べる。目印は取らない。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>常駐していれば <see langword="true"/>。確かめられないときも、常駐しているものとする。</returns>
    public static bool IsRunning(AppPaths paths)
    {
        try
        {
            if (!Mutex.TryOpenExisting(GetMutexName(paths), out var mutex))
                return false;

            mutex.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// 同じ実行ファイルから起動した、ほかのプロセスがあるかを調べる。データの置き場所は問わない。
    /// </summary>
    /// <param name="executable">実行ファイルの絶対パス。<see cref="Kernel32.GetProcessPath"/> と同じ書き方のもの。</param>
    /// <returns>あれば <see langword="true"/>。同じ名前のプロセスの場所を確かめられないときも、あるものとする。</returns>
    public static bool HasOtherProcess(string executable) => HasOtherProcess(executable, Environment.ProcessId);

    /// <summary>
    /// 同じ実行ファイルから起動した、指定したもの以外のプロセスがあるかを調べる。
    /// </summary>
    /// <param name="executable">実行ファイルの絶対パス。</param>
    /// <param name="ownProcessId">数えないプロセスの番号。</param>
    /// <returns>あれば <see langword="true"/>。同じ名前のプロセスの場所を確かめられないときも、あるものとする。</returns>
    internal static bool HasOtherProcess(string executable, int ownProcessId)
    {
        var found = false;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
        {
            using (process)
            {
                if (found || process.Id == ownProcessId)
                    continue;

                try
                {
                    // Process.MainModule は使わない。起動の途中のプロセスで、null や ntdll.dll を返すことがあるため。
                    // 場所がわからないときは、調べている間に終了したのでなければ、あるものとする
                    var file = Kernel32.GetProcessPath(process.Id);
                    found = (file is null || string.Equals(file, executable, StringComparison.OrdinalIgnoreCase)) && !process.HasExited;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    found = true;
                }
            }
        }

        return found;
    }

    /// <summary>
    /// 1つ目の起動であることを示す目印の名前を返す。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>目印の名前。</returns>
    private static string GetMutexName(AppPaths paths) => $@"Local\{paths.InstanceName}";

    /// <summary>
    /// 通知を受け取るウィンドウのタイトルを返す。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>ウィンドウのタイトル。</returns>
    public static string GetMessageWindowTitle(AppPaths paths) => $"{paths.InstanceName}.MessageWindow";

    /// <summary>
    /// 1つ目の起動なら目印を取る。すでに常駐していれば、必要ならウィンドウを開くよう頼む。
    /// </summary>
    /// <remarks>
    /// 1つ目が起動の途中なら、頼めるようになるまで待つ。終わりかけているなら、終わるまで待って目印を取る。
    /// 2つの本体が同じデータを読み書きしないよう、1つ目が終わる前には始めない。
    /// </remarks>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="requestsShow">すでに常駐しているときに、ウィンドウを開くよう頼むかどうか。</param>
    /// <returns>目印。すでに常駐しているか、待っても終わらなければ <see langword="null"/>。</returns>
    public static SingleInstanceGuard? AcquireOrNotify(AppPaths paths, bool requestsShow)
    {
        var title = GetMessageWindowTitle(paths);
        var started = Stopwatch.GetTimestamp();
        do
        {
            if (TryAcquire(paths) is { } guard)
                return guard;

            var window = FindOwnWindow(title, out var processId);
            if (window != 0)
            {
                if (!requestsShow)
                    return null;

                // いま前面に出る権利を持つのはこのプロセスなので、1つ目に譲る
                User32.AllowSetForegroundWindow(processId);
                if (User32.PostMessageW(window, ShowMessage, 0, 0))
                    return null;
            }

            Thread.Sleep(50);
        }
        while (Stopwatch.GetElapsedTime(started) < WaitTimeout);

        return null;
    }

    /// <summary>
    /// 指定のタイトルのウィンドウのうち、同じ名前の実行ファイルから起動したプロセスのものを探す。
    /// 別のアプリが同じタイトルのウィンドウを作っていても、前面に出る権利をそのアプリへ渡さないため。
    /// 置き場所の違う StashLaunch.exe(更新の前後など)どうしでも頼めるよう、フォルダーまでは比べない。
    /// </summary>
    /// <param name="title">ウィンドウのタイトル。</param>
    /// <param name="processId">見つけたウィンドウのプロセス ID。</param>
    /// <returns>見つけたウィンドウ。なければ 0。</returns>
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
    /// <param name="messageWindow">通知を受け取るウィンドウ。</param>
    public void Listen(ShellMessageWindow messageWindow) => messageWindow.AddHook(OnMessage);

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
        if ((uint)message == ShowMessage)
        {
            handled = true;
            _showRequested.OnNext(Unit.Default);
        }

        return 0;
    }

    /// <summary>
    /// 目印を手放す。
    /// </summary>
    public void Dispose()
    {
        _showRequested.Dispose();
        _mutex.Dispose();
    }
}
