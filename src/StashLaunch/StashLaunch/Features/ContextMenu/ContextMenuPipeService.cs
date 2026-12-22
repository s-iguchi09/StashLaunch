using System.IO;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Shared;
using StashLaunch.ShellExtension;
using System.IO.Pipes;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューから送られたパスを、名前付きパイプで受け取る。
/// </summary>
/// <remarks>
/// 接続できるのは同じユーザーのプロセスだけにする。1 回の接続で 1 回分のパスを受け取り、長さのとおりに届いたときだけ知らせる。
/// </remarks>
public sealed class ContextMenuPipeService : BackgroundService
{
    /// <summary>接続してから、送り終えるまで待つ長さ。</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    /// <summary>待ち受けを始められなかったとき、やり直すまで待つ長さ。</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    /// <summary>待ち受けるパイプの名前。</summary>
    private readonly string _pipeName;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<ContextMenuPipeService> _logger;

    /// <summary>受け取ったパスの通知元。</summary>
    private readonly Subject<IReadOnlyList<string>> _received = new();

    /// <summary>受け付けを始めてよいことの知らせ。<see cref="Received"/> を購読する前に受け取ると、パスが捨てられるため。</summary>
    private readonly TaskCompletionSource _accepting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// データの置き場所に合わせたパイプの名前で初期化する。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="logger">ログの出力先。</param>
    public ContextMenuPipeService(AppPaths paths, ILogger<ContextMenuPipeService> logger)
        : this(GetPipeName(paths), logger)
    {
    }

    /// <summary>
    /// パイプの名前を指定して初期化する。
    /// </summary>
    /// <param name="pipeName">待ち受けるパイプの名前。</param>
    /// <param name="logger">ログの出力先。</param>
    internal ContextMenuPipeService(string pipeName, ILogger<ContextMenuPipeService> logger)
    {
        _pipeName = pipeName;
        _logger = logger;
    }

    /// <summary>受け取ったパスの一覧。スレッドプールで通知する。</summary>
    public Observable<IReadOnlyList<string>> Received => _received;

    /// <summary>
    /// 右クリックメニューからの接続を受け付け始める。<see cref="Received"/> を購読してから呼ぶ。
    /// </summary>
    /// <remarks>
    /// 本体が右クリックメニューから起動されたときは、DLL が起動直後に送ってくる。購読より先に受け取ると、そのパスは捨てられる。
    /// </remarks>
    public void StartAccepting() => _accepting.TrySetResult();

    /// <summary>
    /// データの置き場所に合わせたパイプの名前を返す。
    /// </summary>
    /// <remarks>
    /// 右クリックメニューは既定の名前に送る。動作確認でデータの置き場所を変えた本体は、別の名前で待ち受け、常駐中の本体とぶつからないようにする。
    /// </remarks>
    /// <param name="paths">データの置き場所。</param>
    /// <returns>パイプの名前。</returns>
    public static string GetPipeName(AppPaths paths) =>
        paths.InstanceName == "StashLaunch" ? RegisterProtocol.PipeName : $"{RegisterProtocol.PipeName}.{paths.InstanceName}";

    /// <summary>
    /// 止めるまで、接続を 1 つずつ受け付ける。
    /// </summary>
    /// <param name="stoppingToken">止める通知。</param>
    /// <returns>止めるまで完了しないタスク。</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 起動を待たせないよう、すぐスレッドプールへ移る
        await Task.Yield();
        try
        {
            await _accepting.Task.WaitAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _logger.LogInformation("右クリックメニューからの受信を始めました。");

        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                // 同じ名前で待ち受けるほかのプロセスがあれば失敗する(同時に 1 つだけにする)
                pipe = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 別のログオンのセッションなどで同じ名前のパイプがあると、アクセスの拒否で失敗する
                _logger.LogWarning("右クリックメニューからの受信を始められませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
                if (!await DelayAsync(RetryDelay, stoppingToken))
                    return;
                continue;
            }

            await using (pipe)
            {
                try
                {
                    await pipe.WaitForConnectionAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (IOException ex)
                {
                    _logger.LogWarning("右クリックメニューからの接続を受け付けられませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
                    continue;
                }

                var paths = await ReadAsync(pipe, stoppingToken);
                if (paths is { Count: > 0 })
                    _received.OnNext(paths);
            }
        }
    }

    /// <summary>
    /// 1 回分のパスを読む。長さのとおりに届かなければ捨てる。
    /// </summary>
    /// <param name="stream">読む元。</param>
    /// <param name="stoppingToken">止める通知。</param>
    /// <returns>パスの一覧。壊れていたり途中で切れたりしたら <see langword="null"/>。</returns>
    internal async Task<IReadOnlyList<string>?> ReadAsync(Stream stream, CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(ReadTimeout);
        try
        {
            var header = new byte[RegisterProtocol.HeaderSize];
            await stream.ReadExactlyAsync(header, timeout.Token);
            if (!RegisterProtocol.TryReadLength(header, out var length))
            {
                _logger.LogWarning("右クリックメニューから、長さの正しくないデータが届きました。");
                return null;
            }

            var body = new byte[length];
            await stream.ReadExactlyAsync(body, timeout.Token);
            return RegisterProtocol.DecodeBody(body);
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException or OperationCanceledException)
        {
            // 送り手が期限で切ったときなど。途中までの内容では登録しない
            if (!stoppingToken.IsCancellationRequested)
                _logger.LogWarning("右クリックメニューからのデータを最後まで受け取れませんでした。{Type}", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// 待つ。止める通知が来たら待つのをやめる。
    /// </summary>
    /// <param name="delay">待つ長さ。</param>
    /// <param name="stoppingToken">止める通知。</param>
    /// <returns>待ち終えたら <see langword="true"/>、止める通知が来たら <see langword="false"/>。</returns>
    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(delay, stoppingToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// 受信をやめ、通知元を破棄する。
    /// </summary>
    public override void Dispose()
    {
        base.Dispose();
        _received.Dispose();
    }
}
