using Microsoft.Extensions.Logging;
using System.Windows;
using System.Windows.Threading;

namespace StashLaunch.Shared.Logging;

/// <summary>
/// どこでも処理されなかった例外をログに残す。
/// </summary>
/// <param name="logger">記録先。</param>
public sealed class UnhandledExceptionRecorder(ILogger<UnhandledExceptionRecorder> logger)
{
    /// <summary>
    /// 起動が終わったかどうか。終わる前の例外は、半端な状態で常駐しないようアプリを終了させる。
    /// </summary>
    public bool IsStartupCompleted { get; set; }

    /// <summary>
    /// 例外の監視を始める。
    /// </summary>
    /// <param name="application">監視するアプリケーション。</param>
    public void Attach(Application application)
    {
        application.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>
    /// 例外を記録する。
    /// </summary>
    /// <param name="exception">記録する例外。</param>
    public void Record(Exception exception) =>
        logger.LogError(exception, "処理されなかった例外が発生しました。");

    /// <summary>
    /// UI スレッドの例外を記録する。起動後は、1回の失敗で常駐が終わらないよう動作を続ける。
    /// </summary>
    /// <param name="sender">イベントの発生元。</param>
    /// <param name="e">例外の情報。</param>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Record(e.Exception);
        e.Handled = IsStartupCompleted;
    }

    /// <summary>
    /// UI スレッド以外の例外を記録する。この後アプリは終了する。
    /// </summary>
    /// <param name="sender">イベントの発生元。</param>
    /// <param name="e">例外の情報。</param>
    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        logger.LogCritical(e.ExceptionObject as Exception, "アプリを続けられない例外が発生しました。");

    /// <summary>
    /// 待たれなかったタスクの例外を記録する。
    /// </summary>
    /// <param name="sender">イベントの発生元。</param>
    /// <param name="e">例外の情報。</param>
    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Record(e.Exception);
        e.SetObserved();
    }
}
