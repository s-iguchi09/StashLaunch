using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace StashLaunch.ShellVerifier;

/// <summary>
/// 検証役のウィンドウ。自分を背景として置き、別プロセスの本体を実際の入力で操作して、結果を log.txt に書く。
/// </summary>
internal sealed class VerifierWindow : Window
{
    /// <summary>操作に使うキーの仮想キーコード。</summary>
    private const int Alt = 0x12, Shift = 0x10, Ctrl = 0x11, Win = 0x5B, Space = 0x20, Escape = 0x1B, Enter = 0x0D, F4 = 0x73;

    /// <summary>これを超えたら途中でもやめる長さ。</summary>
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(58);

    /// <summary>本体の実行ファイル。</summary>
    private readonly string _exePath;

    /// <summary>結果を書くフォルダ。</summary>
    private readonly string _resultDirectory;

    /// <summary>検証の前にフォーカスを置いておく入力欄。</summary>
    private readonly TextBox _sink = new() { Height = 40, VerticalAlignment = VerticalAlignment.Top };

    /// <summary>較正で色を変える、検証ウィンドウの中央の四角。</summary>
    private readonly Rectangle _marker = new() { Width = 40, Height = 40, Fill = Brushes.SeaGreen };

    /// <summary>検証の開始からの経過時間。</summary>
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();

    /// <summary>結果の書き込み先。</summary>
    private readonly StreamWriter _log;

    /// <summary>検証ウィンドウのハンドル。</summary>
    private nint _self;

    /// <summary>本体のウィンドウのハンドル。</summary>
    private nint _launcher;

    /// <summary>入力欄の位置。</summary>
    private Native.Point _sinkPoint;

    /// <summary>連続の呼び出しでホットキーを押した時刻。本体のログと突き合わせる。</summary>
    private readonly List<long> _pressedAt = [];

    /// <summary>本体のプロセス。</summary>
    private Process? _process;

    /// <summary>
    /// 検証ウィンドウを作る。表示されると検証を始める。
    /// </summary>
    /// <param name="exePath">本体の実行ファイル。</param>
    /// <param name="resultDirectory">結果を書くフォルダ。</param>
    public VerifierWindow(string exePath, string resultDirectory)
    {
        _exePath = exePath;
        _resultDirectory = resultDirectory;
        Directory.CreateDirectory(resultDirectory);
        _log = new(System.IO.Path.Combine(resultDirectory, "log.txt")) { AutoFlush = true };

        Title = "StashLaunch 検証中（約1分、操作しないでください）";
        Width = 1000;
        Height = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var stripes = new Canvas();
        for (var i = 0; i < 20; i++)
        {
            var stripe = new Rectangle { Width = 50, Height = 720, Fill = i % 2 == 0 ? Brushes.OrangeRed : Brushes.SeaGreen };
            Canvas.SetLeft(stripe, i * 50);
            stripes.Children.Add(stripe);
        }

        Content = new Grid { Children = { stripes, _sink, _marker } };
        Loaded += (_, _) =>
        {
            _self = new WindowInteropHelper(this).Handle;
            var point = _sink.PointToScreen(new(30, 20));
            _sinkPoint = new() { X = (int)point.X, Y = (int)point.Y };
            new Thread(RunAll) { IsBackground = true }.Start();
        };
    }

    /// <summary>
    /// すべての検証を順に行い、最後に必ず後片付けをする。
    /// </summary>
    private void RunAll()
    {
        Native.GetCursorPos(out var cursor);
        try
        {
            StartLauncher();
            EnsureFront();
            var ime = GetIme(_self);
            Calibrate(20);
            VerifyRepeatedShow(50);
            VerifyTyping("英字", isImeOn: false, count: 10, ['A', 'B', 'C'], "abc");
            VerifyTyping("日本語IME", isImeOn: true, count: 20, ['K', 'A'], "か");
            SetIme(_self, ime);
            VerifySecondInstance();
            VerifyOtherScreen();
            VerifyVirtualDesktop();
            VerifyAltF4();
            VerifyTray();
        }
        catch (Exception ex)
        {
            Log("中断 " + ex);
        }
        finally
        {
            // 後片付けの1つが失敗しても、残りと終了までは必ず行う
            TryCleanUp(() => Native.Send(Native.Key(Alt, true), Native.Key(Shift, true), Native.Key(Ctrl, true), Native.Key(Win, true)));
            TryCleanUp(() =>
            {
                if (_process is { HasExited: false })
                    _process.Kill();
            });
            TryCleanUp(() => Native.SetCursorPos(cursor.X, cursor.Y));
            TryCleanUp(() => Log($"終了 {_elapsed.Elapsed.TotalSeconds:F0}秒"));
            Dispatcher.Invoke(Application.Current.Shutdown);
        }
    }

    /// <summary>
    /// 後片付けを1つ行う。失敗しても例外を外へ出さない。
    /// </summary>
    /// <param name="action">後片付けの処理。</param>
    private static void TryCleanUp(Action action)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            // 後片付けの失敗は、残りの後片付けを止める理由にしない
        }
    }

    /// <summary>
    /// 本体を、検証専用のデータの置き場所で起動する。
    /// </summary>
    private void StartLauncher()
    {
        var started = Stopwatch.GetTimestamp();
        _process = StartProcess();
        WaitFor("本体のウィンドウ", 10000, () =>
        {
            for (var window = Native.FindWindowExW(0, 0, null, "StashLaunch"); window != 0; window = Native.FindWindowExW(0, window, null, "StashLaunch"))
            {
                Native.GetWindowThreadProcessId(window, out var id);
                if (id == _process.Id && Native.IsWindowVisible(window))
                    _launcher = window;
            }

            return _launcher != 0;
        });
        Log($"起動 ウィンドウの用意まで {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}ms 見えていない={!Native.IsShown(_launcher)}");
        Thread.Sleep(1000);
    }

    /// <summary>
    /// 本体のプロセスを作る。
    /// </summary>
    /// <returns>プロセス。</returns>
    private Process StartProcess()
    {
        var info = new ProcessStartInfo(_exePath) { UseShellExecute = false };
        info.Environment["STASHLAUNCH_DATA_DIR"] = System.IO.Path.Combine(_resultDirectory, "data");
        info.Environment["STASHLAUNCH_LOG_LEVEL"] = "Debug";
        return Process.Start(info)!;
    }

    /// <summary>
    /// 検証ウィンドウの中央の色を自分で変え、画面の色の変化として読み取れるまでの時間を測る。
    /// WPF の描画、DWM の合成、GetPixel の遅れの合計で、ランチャーの計測に含まれる下限の目安になる。
    /// </summary>
    /// <param name="count">回数。</param>
    private void Calibrate(int count)
    {
        Native.GetWindowRect(_self, out var rect);
        int x = (rect.Left + rect.Right) / 2, y = (rect.Top + rect.Bottom) / 2;
        var times = new List<double>();
        var dc = Native.GetDC(0);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var before = Native.GetPixel(dc, x, y);
                var started = Stopwatch.GetTimestamp();
                Dispatcher.Invoke(() => _marker.Fill = i % 2 == 0 ? Brushes.MediumPurple : Brushes.SeaGreen);
                while (Native.GetPixel(dc, x, y) == before)
                {
                    if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > 1000)
                        throw new TimeoutException("較正で色が変わらない");
                }

                times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                Thread.Sleep(50);
            }
        }
        finally
        {
            Native.ReleaseDC(0, dc);
        }

        Log($"較正 自分のウィンドウの色の変化を読むまで {Summarize(times)}");
    }

    /// <summary>
    /// 連続で呼び出し、画面に出るまでの時間とフォーカスを調べる。隠し方は、ホットキー、Esc、ほかのウィンドウのクリックを順に使う。
    /// </summary>
    /// <param name="count">回数。</param>
    private void VerifyRepeatedShow(int count)
    {
        var shown = new List<double>();
        var focused = new List<double>();
        int focusFailures = 0, returnFailures = 0;
        for (var i = 0; i < count; i++)
        {
            EnsureFront();
            var (foregroundTime, pixelTime) = MeasureShow();
            focused.Add(foregroundTime);
            shown.Add(pixelTime);
            if (Native.GetForegroundWindow() != _launcher || !IsSearchBoxFocused())
                focusFailures++;
            if (i == count - 1)
            {
                Thread.Sleep(300);
                Capture();
            }

            switch (i % 3)
            {
                case 0: PressHotkey(); break;
                case 1: Native.Send(Native.Chord(Escape)); break;
                default: ClickSink(); break;
            }

            WaitFor("隠れる", 2000, () => !Native.IsShown(_launcher));
            Thread.Sleep(60);
            if (Native.GetForegroundWindow() != _self)
                returnFailures++;
        }

        Log($"連続{count}回 画面に出るまで {Summarize(shown)}");
        Log($"連続{count}回 前面になるまで {Summarize(focused)}");
        Log($"連続{count}回 検索欄のフォーカス失敗={focusFailures} 元のウィンドウへ戻らない={returnFailures}");
        Log("  個別(ms) " + string.Join(' ', shown.Select(v => v.ToString("F0"))));
        Log("  押した時刻 " + string.Join(' ', _pressedAt));
    }

    /// <summary>
    /// ホットキーを押し、前面になるまでと、画面の色が変わるまでの時間を測る。
    /// </summary>
    /// <returns>それぞれの時間(ミリ秒)。</returns>
    private (double Foreground, double Pixel) MeasureShow()
    {
        // 本体のウィンドウは検証ウィンドウと同じく画面の中央に出るので、検証ウィンドウの中央の色を見張る
        Native.GetWindowRect(_self, out var rect);
        int x = (rect.Left + rect.Right) / 2, y = (rect.Top + rect.Bottom) / 2;
        var dc = Native.GetDC(0);
        try
        {
            var before = Native.GetPixel(dc, x, y);
            double foreground = 0;
            var started = Stopwatch.GetTimestamp();
            PressHotkey();
            _pressedAt.Add(started);
            while (true)
            {
                var isForeground = Native.GetForegroundWindow() == _launcher;
                var isPixelChanged = Native.GetPixel(dc, x, y) != before;
                var now = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (foreground == 0 && isForeground)
                    foreground = now;
                if (foreground != 0 && isPixelChanged)
                    return (foreground, now);
                if (now > 2000)
                    throw new TimeoutException($"表示されない 前面={isForeground} 色の変化={isPixelChanged}");
            }
        }
        finally
        {
            Native.ReleaseDC(0, dc);
        }
    }

    /// <summary>
    /// ホットキーの直後に入力し、1文字目から届くかどうかを調べる。
    /// </summary>
    /// <param name="name">検証の名前。</param>
    /// <param name="isImeOn">IME を使うかどうか。</param>
    /// <param name="count">回数。</param>
    /// <param name="keys">入力するキー。</param>
    /// <param name="expected">検索欄に入るはずの文字列。</param>
    private void VerifyTyping(string name, bool isImeOn, int count, int[] keys, string expected)
    {
        // IME の状態はウィンドウごとなので、先に両方のウィンドウで切り替えておく
        EnsureFront();
        SetIme(_self, isImeOn);
        Open();
        SetIme(_launcher, isImeOn);
        Thread.Sleep(100);
        CloseByEscape();

        int succeeded = 0, imeMismatches = 0;
        for (var i = 0; i < count; i++)
        {
            EnsureFront();
            // 人が打てるいちばん早い時機として、前面が切り替わった直後に打つ。
            // ホットキーと文字をまとめて送ると、前面が切り替わる前に文字が元のウィンドウへ届いてしまう
            Native.Send(HotkeyInputs());
            WaitFor("前面", 2000, () => Native.GetForegroundWindow() == _launcher);
            Native.Send([.. keys.SelectMany(k => Native.Chord(k))]);
            WaitFor("表示", 2000, () => Native.IsShown(_launcher));
            Thread.Sleep(150);
            if (GetIme(_launcher) != isImeOn)
                imeMismatches++;
            if (isImeOn)
            {
                Native.Send(Native.Chord(Enter));
                Thread.Sleep(80);
            }

            var text = ReadSearchBox();
            if (text == expected)
                succeeded++;
            else
                Log($"  {name} {i + 1}回目: 「{text}」 元のウィンドウ: 「{Dispatcher.Invoke(() => _sink.Text)}」");
            Dispatcher.Invoke(_sink.Clear);
            CloseByEscape();
        }

        Log($"呼び出し直後の{name} 成功={succeeded}/{count} IMEの状態の不一致={imeMismatches}");
    }

    /// <summary>
    /// 2つ目を起動すると1つ目のウィンドウが開いて、2つ目は終わることを調べる。
    /// </summary>
    private void VerifySecondInstance()
    {
        EnsureFront();
        using var second = StartProcess();
        try
        {
            WaitFor("2つ目の起動による表示", 5000, () => Native.IsShown(_launcher) && Native.GetForegroundWindow() == _launcher);
            var hasExited = second.WaitForExit(3000);
            Log($"多重起動 1つ目のウィンドウが前面={Native.GetForegroundWindow() == _launcher} フォーカス={IsSearchBoxFocused()} 2つ目が終了={hasExited}");
            CloseByEscape();
        }
        finally
        {
            // 多重起動の防止が効かずに2つ目が常駐した場合も、残さない
            if (!second.HasExited)
                second.Kill();
        }
    }

    /// <summary>
    /// カーソルを主画面以外へ動かし、その画面の中央に出ることを調べる。
    /// </summary>
    private void VerifyOtherScreen()
    {
        var left = (int)SystemParameters.VirtualScreenLeft;
        if (left >= 0)
        {
            Log("別の画面 主画面の左に画面がないため省略");
            return;
        }

        EnsureFront();
        Native.SetCursorPos(left / 2, (int)(SystemParameters.VirtualScreenTop + (SystemParameters.VirtualScreenHeight / 2)));
        Open();
        Native.GetWindowRect(_launcher, out var rect);
        Log($"別の画面 範囲=({rect.Left},{rect.Top})-({rect.Right},{rect.Bottom}) フォーカス={IsSearchBoxFocused()}");
        CloseByEscape();
    }

    /// <summary>
    /// 新しい仮想デスクトップで呼び出し、デスクトップが切り替わらずに出ることを調べる。
    /// </summary>
    private void VerifyVirtualDesktop()
    {
        EnsureFront();
        Native.Send(Native.Chord(Win, Ctrl, 'D'));
        WaitFor("仮想デスクトップの作成", 3000, () => !Native.IsShown(_self));
        try
        {
            Thread.Sleep(700);
            Open();
            Thread.Sleep(500);
            var isSameDesktop = !Native.IsShown(_self);
            Log($"仮想デスクトップ 切り替わらずに表示={isSameDesktop && Native.IsShown(_launcher)} フォーカス={IsSearchBoxFocused()}");
            CloseByEscape();
        }
        finally
        {
            // Win+Ctrl+F4 はいまのデスクトップを閉じるので、作ったデスクトップにいるときだけ送る。
            // 元のデスクトップへ戻ってしまったときは、利用者のデスクトップを閉じないよう、作ったものを残して知らせる
            if (!Native.IsShown(_self))
            {
                Native.Send(Native.Chord(Win, Ctrl, F4));

                // 閉じると左隣のデスクトップへ移る。元のデスクトップが左隣でないときは、
                // 検証ウィンドウを前面に出して、検証ウィンドウのあるデスクトップへ切り替えさせる
                Thread.Sleep(700);
                if (!Native.IsShown(_self))
                    Native.SetForegroundWindow(_self);
                WaitFor("元のデスクトップ", 3000, () => Native.IsShown(_self));
                Thread.Sleep(500);
            }
            else
            {
                Log("仮想デスクトップ 元のデスクトップへ戻ったため、作ったデスクトップは残っている");
            }
        }
    }

    /// <summary>
    /// トレイのアイコンの通知を送り、「開く」と「終了」が効くことを調べる。
    /// </summary>
    private void VerifyTray()
    {
        const uint callbackMessage = 0x8001;
        const int iconSelected = 0x0400, contextMenu = 0x007B;
        EnsureFront();

        nint messageWindow = 0;
        for (var window = Native.FindWindowExW(0, 0, null, null); window != 0; window = Native.FindWindowExW(0, window, null, null))
        {
            Native.GetWindowThreadProcessId(window, out var id);
            if (id == _process!.Id && GetTitle(window).EndsWith(".MessageWindow", StringComparison.Ordinal))
                messageWindow = window;
        }

        Native.PostMessageW(messageWindow, callbackMessage, 0, iconSelected);
        WaitFor("トレイからの表示", 2000, () => Native.IsShown(_launcher));
        Log("トレイ アイコンの選択で表示=True");
        EnsureFront();
        WaitFor("隠れる", 2000, () => !Native.IsShown(_launcher));

        var position = (nint)(((_sinkPoint.Y + 100) << 16) | (_sinkPoint.X & 0xFFFF));
        Native.PostMessageW(messageWindow, callbackMessage, position, contextMenu);
        nint menu = 0;
        WaitFor("メニュー", 2000, () => (menu = FindVisibleMenu()) != 0);
        Thread.Sleep(300);

        // 項目は「開く」「終了」の順に2つ並ぶ
        Native.GetWindowRect(menu, out var menuRect);
        var clickPoint = ((menuRect.Left + menuRect.Right) / 2, menuRect.Top + ((menuRect.Bottom - menuRect.Top) * 3 / 4));
        Native.SetCursorPos(clickPoint.Item1, clickPoint.Item2);
        Thread.Sleep(100);
        Native.GetCursorPos(out var cursor);
        Log($"トレイ メニュー=({menuRect.Left},{menuRect.Top})-({menuRect.Right},{menuRect.Bottom}) カーソル=({cursor.X},{cursor.Y}) 前面がメニューの持ち主={Native.GetForegroundWindow() == messageWindow}");
        Native.Click();
        var hasExited = _process!.WaitForExit(5000);
        Log($"トレイ 「終了」で終了={hasExited} 終了コード={(hasExited ? _process.ExitCode : null)}");
    }

    /// <summary>
    /// 表示中のポップアップメニューを探す。同じ種類のウィンドウは、見えないものが常に1つある。
    /// </summary>
    /// <returns>メニューのウィンドウ。なければ 0。</returns>
    private static nint FindVisibleMenu()
    {
        for (var window = Native.FindWindowExW(0, 0, "#32768", null); window != 0; window = Native.FindWindowExW(0, window, "#32768", null))
        {
            if (Native.IsWindowVisible(window))
                return window;
        }

        return 0;
    }

    /// <summary>
    /// ウィンドウのタイトルを返す。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <returns>タイトル。</returns>
    private static string GetTitle(nint window)
    {
        var text = new System.Text.StringBuilder(256);
        GetWindowTextW(window, text, text.Capacity);
        return text.ToString();

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetWindowTextW(nint window, System.Text.StringBuilder text, int count);
    }

    /// <summary>
    /// ホットキーの入力を作る。
    /// </summary>
    /// <returns>入力。</returns>
    private static Native.Input[] HotkeyInputs() => Native.Chord(Alt, Shift, Space);

    /// <summary>
    /// ホットキーを押す。
    /// </summary>
    private static void PressHotkey() => Native.Send(HotkeyInputs());

    /// <summary>
    /// ホットキーで本体のウィンドウを開く。
    /// </summary>
    private void Open()
    {
        PressHotkey();
        WaitFor("表示", 2000, () => Native.IsShown(_launcher) && Native.GetForegroundWindow() == _launcher);
    }

    /// <summary>
    /// Esc で本体のウィンドウを隠す。
    /// </summary>
    private void CloseByEscape()
    {
        Native.Send(Native.Chord(Escape));
        WaitFor("Esc で隠れる", 2000, () => !Native.IsShown(_launcher));
        Thread.Sleep(60);
    }

    /// <summary>
    /// Alt+F4 でウィンドウが隠れるだけで、アプリは終了しないことを調べる。
    /// </summary>
    private void VerifyAltF4()
    {
        EnsureFront();
        Open();
        Native.Send(Native.Chord(Alt, F4));
        var isHidden = false;
        try
        {
            WaitFor("Alt+F4 で隠れる", 2000, () => !Native.IsShown(_launcher));
            isHidden = true;
        }
        catch (TimeoutException)
        {
        }

        Thread.Sleep(300);
        var isAlive = !_process!.HasExited;
        Open();
        var isReopened = Native.IsShown(_launcher);
        CloseByEscape();
        Log($"Alt+F4 隠れる={isHidden} アプリが残る={isAlive} もう一度表示={isReopened}");
    }

    /// <summary>
    /// 検証ウィンドウの入力欄をクリックする。
    /// </summary>
    private void ClickSink()
    {
        Native.SetCursorPos(_sinkPoint.X, _sinkPoint.Y);
        Native.Click();
    }

    /// <summary>
    /// 検証ウィンドウを前面にする。カーソルも検証ウィンドウの上に戻す。
    /// </summary>
    private void EnsureFront()
    {
        if (_elapsed.Elapsed > TimeLimit)
            throw new TimeoutException("制限時間を超えた");

        Native.SetCursorPos(_sinkPoint.X, _sinkPoint.Y);
        for (var i = 0; i < 5; i++)
        {
            if (Native.GetForegroundWindow() == _self)
                return;
            ClickSink();
            Thread.Sleep(200);
        }

        throw new InvalidOperationException("検証ウィンドウが前面になれない");
    }

    /// <summary>
    /// 条件を満たすまで待つ。
    /// </summary>
    /// <param name="name">待つものの名前。</param>
    /// <param name="timeout">待つ長さ(ミリ秒)。</param>
    /// <param name="condition">条件。</param>
    private static void WaitFor(string name, int timeout, Func<bool> condition)
    {
        var started = Stopwatch.GetTimestamp();
        while (!condition())
        {
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > timeout)
                throw new TimeoutException($"待っても起きない: {name}");
            Thread.Sleep(5);
        }
    }

    /// <summary>
    /// 検索欄にフォーカスがあるかどうかを返す。
    /// </summary>
    /// <returns>フォーカスがあれば <see langword="true"/>。</returns>
    private bool IsSearchBoxFocused()
    {
        var element = AutomationElement.FocusedElement;
        return element.Current.ProcessId == _process!.Id && element.Current.AutomationId == "SearchBox";
    }

    /// <summary>
    /// 検索欄の文字列を返す。
    /// </summary>
    /// <returns>文字列。</returns>
    private string ReadSearchBox()
    {
        var box = AutomationElement.FromHandle(_launcher).FindFirst(
            TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SearchBox"));
        return ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
    }

    /// <summary>
    /// IME が有効かどうかを返す。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <returns>有効なら <see langword="true"/>。</returns>
    private static bool GetIme(nint window) =>
        SendToIme(Native.ImmGetDefaultIMEWnd(window), 0x0005, 0) != 0;

    /// <summary>
    /// IME を切り替える。有効にするときは、ローマ字入力のひらがなにする。
    /// </summary>
    /// <param name="window">ウィンドウ。</param>
    /// <param name="isOn">有効にするなら <see langword="true"/>。</param>
    private static void SetIme(nint window, bool isOn)
    {
        var ime = Native.ImmGetDefaultIMEWnd(window);
        SendToIme(ime, 0x0006, isOn ? 1 : 0);
        if (isOn)
            SendToIme(ime, 0x0002, 0x19);
    }

    /// <summary>
    /// IME のウィンドウへ WM_IME_CONTROL を送る。相手が応答しなくても、検証が止まらないよう期限を付ける。
    /// </summary>
    /// <param name="ime">IME のウィンドウ。</param>
    /// <param name="command">命令(IMC_*)。</param>
    /// <param name="value">命令の値。</param>
    /// <returns>応答の値。</returns>
    /// <exception cref="TimeoutException">期限までに応答がなかった。</exception>
    private static nint SendToIme(nint ime, nint command, nint value)
    {
        const uint abortIfHung = 0x0002;
        if (Native.SendMessageTimeoutW(ime, 0x0283, command, value, abortIfHung, 1000, out var result) == 0)
            throw new TimeoutException("IME のウィンドウが応答しない");
        return result;
    }

    /// <summary>
    /// 測った時間をまとめる。
    /// </summary>
    /// <param name="values">時間(ミリ秒)。</param>
    /// <returns>初回、中央値、95%値、最大。</returns>
    private static string Summarize(List<double> values)
    {
        var sorted = values.Order().ToArray();
        return $"初回={values[0]:F0}ms 中央値={sorted[sorted.Length / 2]:F0}ms "
            + $"95%={sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1]:F0}ms 最大={sorted[^1]:F0}ms "
            + $"100ms以内={values.Count(v => v <= 100)}/{values.Count}";
    }

    /// <summary>
    /// 検証ウィンドウの範囲だけを撮影する。
    /// </summary>
    private void Capture()
    {
        Native.GetWindowRect(_self, out var rect);
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        var screen = Native.GetDC(0);
        var memory = Native.CreateCompatibleDC(screen);
        var bitmap = Native.CreateCompatibleBitmap(screen, width, height);
        Native.SelectObject(memory, bitmap);
        Native.BitBlt(memory, 0, 0, width, height, screen, rect.Left, rect.Top, 0x00CC0020);
        Native.ReleaseDC(0, screen);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(
            Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())));
        using (var file = File.Create(System.IO.Path.Combine(_resultDirectory, "window.png")))
            encoder.Save(file);
        Native.DeleteDC(memory);
        Native.DeleteObject(bitmap);
    }

    /// <summary>
    /// 結果を1行書く。
    /// </summary>
    /// <param name="text">内容。</param>
    private void Log(string text) => _log.WriteLine(text);
}
