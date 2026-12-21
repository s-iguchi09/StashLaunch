namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// 渡された処理を 1 つずつ順に行う同期コンテキスト。UI スレッドの代わりに使う。
/// </summary>
/// <remarks>
/// これが無いと、ViewModel の続きの処理がスレッドプールで動き、テストが読んでいる間に一覧が変わる。
/// </remarks>
public sealed class SerialSynchronizationContext : SynchronizationContext
{
    /// <summary>1 つずつ順に行うスケジューラー。</summary>
    private readonly TaskScheduler _scheduler = new ConcurrentExclusiveSchedulerPair().ExclusiveScheduler;

    /// <summary>
    /// 処理を順番待ちに入れる。
    /// </summary>
    /// <param name="d">処理。</param>
    /// <param name="state">処理に渡す値。</param>
    public override void Post(SendOrPostCallback d, object? state) =>
        Task.Factory.StartNew(() => Run(d, state), CancellationToken.None, TaskCreationOptions.DenyChildAttach, _scheduler);

    /// <summary>
    /// このコンテキストを今のものにして、処理を行う。
    /// </summary>
    /// <param name="d">処理。</param>
    /// <param name="state">処理に渡す値。</param>
    private void Run(SendOrPostCallback d, object? state)
    {
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            d(state);
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }
}
