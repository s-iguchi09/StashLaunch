using System.Collections.Concurrent;

namespace StashLaunch.Shared;

/// <summary>
/// シングルスレッドアパートメント(STA)の専用スレッドで、頼まれた処理を順に実行する。
/// シェルの COM のように STA を前提とする処理を、UI のスレッドを止めずに呼ぶために使う。
/// </summary>
public sealed class StaWorker : IDisposable
{
    /// <summary>実行を待っている処理。</summary>
    private readonly BlockingCollection<Action> _queue = [];

    /// <summary>処理を実行するスレッド。</summary>
    private readonly Thread _thread;

    /// <summary>破棄を始めたかどうか。</summary>
    private int _isDisposed;

    /// <summary>
    /// 専用スレッドを始める。
    /// </summary>
    /// <param name="name">スレッドの名前(デバッグ用)。</param>
    public StaWorker(string name)
    {
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>
    /// 処理を専用スレッドで実行する。
    /// </summary>
    /// <typeparam name="T">結果の型。</typeparam>
    /// <param name="work">処理。</param>
    /// <returns>処理の結果。処理が投げた例外もそのまま伝わる。</returns>
    public Task<T> RunAsync<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _queue.Add(() =>
            {
                try
                {
                    completion.SetResult(work());
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            });
        }
        catch (InvalidOperationException)
        {
            // 破棄の後に頼まれたときは、実行せずに取り消す
            completion.SetCanceled();
        }

        return completion.Task;
    }

    /// <summary>
    /// 受け付けをやめ、待っている処理を終えてからスレッドを止める。2 回目からは何もしない。
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            return;

        _queue.CompleteAdding();

        // 実行中の処理が長引いて止まりきらないときは、スレッドがまだ読むので破棄しない(背景スレッドなので終了時に止まる)
        if (_thread.Join(TimeSpan.FromSeconds(2)))
            _queue.Dispose();
    }

    /// <summary>
    /// 頼まれた処理を順に実行する。
    /// </summary>
    private void Run()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
            work();
    }
}
