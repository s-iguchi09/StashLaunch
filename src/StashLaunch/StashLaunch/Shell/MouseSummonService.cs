using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Shared.Interop;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace StashLaunch.Shell;

/// <summary>
/// カーソルが画面の隅や端で止まったことを知らせる。設定で使うようにしたときだけ見張る。
/// </summary>
/// <remarks>
/// マウスのフックは使わない。フックは、カーソルを動かすたびにこのアプリの処理を待たせるため、
/// 負荷が高いときにカーソルが遅れる。別のスレッドで決まった間隔ごとに位置を読むだけなら、カーソルの動きには関わらない。
/// </remarks>
/// <param name="logger">ログの出力先。</param>
public sealed class MouseSummonService(ILogger<MouseSummonService> logger) : IDisposable
{
    /// <summary>カーソルの位置を読む間隔。</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    /// <summary>止まったことの通知元。</summary>
    private readonly Subject<Unit> _summoned = new();

    /// <summary>見張りを止めるためのもの。見張っていなければ <see langword="null"/>。</summary>
    private CancellationTokenSource? _watching;

    /// <summary>見張っている隅と端。</summary>
    private IReadOnlyList<ScreenPlace> _places = [];

    /// <summary>カーソルが隅や端で止まった。見張りのスレッドで流れる。</summary>
    public Observable<Unit> Summoned => _summoned;

    /// <summary>
    /// 設定に合わせて、見張りを始めるか止める。見張る場所が変わらなければ何もしない。UI スレッドで呼ぶ。
    /// </summary>
    /// <param name="settings">設定。</param>
    public void Apply(AppSettings settings)
    {
        IReadOnlyList<ScreenPlace> places = settings.SummonByMouse ? settings.SummonPlaces : [];
        if (places.SequenceEqual(_places))
            return;

        Stop();
        _places = places;
        if (places.Count == 0)
            return;

        _watching = new CancellationTokenSource();
        var token = _watching.Token;
        _ = Task.Run(() => WatchAsync([.. places], token), CancellationToken.None);
        logger.LogInformation("画面の隅と端での呼び出しを始めました。{Places}", string.Join(", ", places));
    }

    /// <summary>
    /// 見張りを止める。
    /// </summary>
    public void Dispose()
    {
        Stop();
        _summoned.Dispose();
    }

    /// <summary>
    /// 見張りを止める。見張っていなければ何もしない。
    /// </summary>
    private void Stop()
    {
        _watching?.Cancel();
        _watching?.Dispose();
        _watching = null;
    }

    /// <summary>
    /// 止められるまで、カーソルの位置を読み続ける。
    /// </summary>
    /// <param name="places">見張る隅と端。</param>
    /// <param name="cancellationToken">見張りを止める合図。</param>
    /// <returns>止められたら完了するタスク。</returns>
    private async Task WatchAsync(HashSet<ScreenPlace> places, CancellationToken cancellationToken)
    {
        var detector = new HoverDetector();
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (IsSummoned(detector, places) && !cancellationToken.IsCancellationRequested)
                    _summoned.OnNext(Unit.Default);
            }
        }
        catch (OperationCanceledException)
        {
            // 設定で止めたか、アプリを終了した
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "画面の隅と端の見張りが止まりました。");
        }
    }

    /// <summary>
    /// カーソルの位置を1回読み、呼び出してよいかを返す。
    /// </summary>
    /// <param name="detector">止まったかどうかの判断。</param>
    /// <param name="places">見張る隅と端。</param>
    /// <returns>呼び出してよければ <see langword="true"/>。</returns>
    private bool IsSummoned(HoverDetector detector, HashSet<ScreenPlace> places)
    {
        // ロック画面や UAC の画面が出ている間は読めない
        if (!User32.GetCursorPos(out var cursor))
        {
            detector.Reset();
            return false;
        }

        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!User32.GetMonitorInfoW(User32.MonitorFromPoint(cursor, User32.MONITOR_DEFAULTTONEAREST), ref info))
        {
            detector.Reset();
            return false;
        }

        var monitor = info.Monitor;
        var place = ScreenPlaceFinder.Find(
            new Int32Rect(monitor.Left, monitor.Top, monitor.Right - monitor.Left, monitor.Bottom - monitor.Top),
            cursor.X,
            cursor.Y,
            (x, y) => User32.MonitorFromPoint(new NativePoint { X = x, Y = y }, User32.MONITOR_DEFAULTTONULL) != 0);
        if (!places.Contains(place))
            place = ScreenPlace.None;

        var time = Stopwatch.GetElapsedTime(0);
        if (!detector.Update(time, place, cursor.X, cursor.Y, IsButtonPressed()))
            return false;

        if (FullScreenDetector.IsFullScreen(cursor, monitor))
        {
            logger.LogDebug("全画面のアプリを使っているので、呼び出しませんでした。{Place}", place);
            return false;
        }

        logger.LogDebug("画面の隅か端で呼び出します。{Place}", place);
        return true;
    }

    /// <summary>
    /// マウスのボタンが押されているか、前に調べてから押されたかを返す。調べる間隔より短いクリックも見つけるため、両方を見る。
    /// </summary>
    /// <returns>どれかのボタンが当てはまれば <see langword="true"/>。</returns>
    private static bool IsButtonPressed()
    {
        // 前に調べてから押されたかは、読むと消えるので、途中で打ち切らずにすべて読む
        var isLeft = User32.GetAsyncKeyState(User32.VK_LBUTTON) != 0;
        var isRight = User32.GetAsyncKeyState(User32.VK_RBUTTON) != 0;
        var isMiddle = User32.GetAsyncKeyState(User32.VK_MBUTTON) != 0;
        var isBack = User32.GetAsyncKeyState(User32.VK_XBUTTON1) != 0;
        var isForward = User32.GetAsyncKeyState(User32.VK_XBUTTON2) != 0;
        return isLeft || isRight || isMiddle || isBack || isForward;
    }
}
