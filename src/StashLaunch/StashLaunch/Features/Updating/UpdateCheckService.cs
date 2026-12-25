using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Mediator;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 起動してしばらくしたら、新しい版を 1 回だけ確かめる。
/// </summary>
/// <param name="mediator">要求の送り先。</param>
/// <param name="time">時刻と待ち時間の元。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class UpdateCheckService(IMediator mediator, TimeProvider time, ILogger<UpdateCheckService> logger) : BackgroundService
{
    /// <summary>起動してから確かめるまでの長さ。起動の直後の、索引の読み込みなどと重ならないようにする。</summary>
    internal static readonly TimeSpan Delay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 待ってから確かめる。通信できないときなどは、次の起動でまた確かめるので、ログに残すだけにする。
    /// </summary>
    /// <param name="stoppingToken">終了の通知。</param>
    /// <returns>確かめ終えたら完了するタスク。</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(Delay, time, stoppingToken).ConfigureAwait(false);
            await mediator.SendAsync(new PrepareUpdateCommand(), stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 終了するので、何もしない
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "新しい版を確かめられませんでした。");
        }
    }
}
