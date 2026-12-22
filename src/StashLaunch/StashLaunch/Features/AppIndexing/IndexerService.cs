using Microsoft.Extensions.Logging;
using StashLaunch.Shared;
using System.Diagnostics;
using System.IO;
using Windows.ApplicationModel;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// 検索の索引を作り、変更を見張って作り直す。
/// </summary>
/// <remarks>
/// 索引の元は 3 つ。アプリの一覧(スタートメニューとストアアプリ)、デスクトップ、設定で指定したフォルダ。
/// 変更を見つけたら、少し待ってから(続けて変わるときはまとめて)その元だけを読み直す。
/// </remarks>
public sealed class IndexerService : IDisposable
{
    /// <summary>アプリの一覧の名前。まとめるときは、名前の順に先のものを残す。</summary>
    public const string AppsSource = "1-apps";

    /// <summary>デスクトップの名前。</summary>
    public const string DesktopSource = "2-desktop";

    /// <summary>指定のフォルダの名前。</summary>
    public const string FoldersSource = "3-folders";

    /// <summary>まだ無いフォルダができたかを確かめる間隔。</summary>
    private static readonly TimeSpan MissingFolderCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>変更を見つけてから読み直すまで待つ長さ。</summary>
    private static readonly TimeSpan RescanDelay = TimeSpan.FromSeconds(2);

    /// <summary>索引。</summary>
    private readonly AppIndex _index;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<IndexerService> _logger;

    /// <summary>アプリの一覧を読む STA のスレッド。</summary>
    private readonly StaWorker _sta = new("StashLaunch.Indexer");

    /// <summary>止める通知。</summary>
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>ファイルの変更の見張り。</summary>
    private readonly List<FileSystemWatcher> _watchers = [];

    /// <summary>読み直しを待っている元ごとの、待ちの取り消し。</summary>
    private readonly Dictionary<string, CancellationTokenSource> _pendingRescans = [];

    /// <summary>読み直しの予定を書き換えるときのロック。</summary>
    private readonly Lock _lock = new();

    /// <summary>元ごとに、読み直しを 1 つずつ行うための門。</summary>
    private readonly Dictionary<string, SemaphoreSlim> _scanGates = new()
    {
        [AppsSource] = new(1, 1),
        [DesktopSource] = new(1, 1),
        [FoldersSource] = new(1, 1),
    };

    /// <summary>アプリの入れ替えの通知元。購読をやめるために持っておく。</summary>
    private PackageCatalog? _catalog;

    /// <summary>指定のフォルダ。</summary>
    private IReadOnlyList<string> _folders = [];

    /// <summary>見張りたいが、まだ無いフォルダ。できたら見張りを始めて読み直す。</summary>
    private readonly List<(string Folder, bool Recursive, string Source)> _missingFolders = [];

    /// <summary>まだ無いフォルダを確かめるタイマー。</summary>
    private ITimer? _missingFolderTimer;

    /// <summary>
    /// 索引を指定して初期化する。
    /// </summary>
    /// <param name="index">索引。</param>
    /// <param name="logger">ログの出力先。</param>
    public IndexerService(AppIndex index, ILogger<IndexerService> logger)
    {
        _index = index;
        _logger = logger;
    }

    /// <summary>
    /// 索引を作り始め、変更の見張りを始める。待たずに戻る。
    /// </summary>
    /// <remarks>
    /// ネットワークのフォルダは確かめるだけでも遅いことがあるので、見張りの準備も別のスレッドで行う。
    /// </remarks>
    /// <param name="folders">設定で指定したフォルダ。</param>
    public void Start(IReadOnlyList<string> folders)
    {
        _folders = folders.Where(Path.IsPathFullyQualified).ToList();
        _ = Task.Run(StartCore);
    }

    /// <summary>
    /// 見張りを始めてから、索引を作り始める。見張りより先に読むと、その間にできたファイルを取りこぼすため。
    /// </summary>
    private void StartCore()
    {
        try
        {
            WatchAll();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "フォルダの変更の見張りを始められませんでした。");
        }

        _ = ScanAsync(AppsSource);
        _ = ScanAsync(DesktopSource);
        _ = ScanAsync(FoldersSource);
    }

    /// <summary>
    /// 索引の元のフォルダと、ストアアプリの入れ替えを見張る。
    /// </summary>
    private void WatchAll()
    {
        Watch(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), true, AppsSource);
        Watch(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), true, AppsSource);
        foreach (var desktop in DesktopFolders())
            Watch(desktop, false, DesktopSource);
        foreach (var folder in _folders)
            Watch(folder, true, FoldersSource);

        try
        {
            // ストアアプリを入れたり消したりしたら、アプリの一覧を読み直す
            _catalog = PackageCatalog.OpenForCurrentUser();
            _catalog.PackageInstalling += (_, args) => { if (args.IsComplete) ScheduleRescan(AppsSource); };
            _catalog.PackageUninstalling += (_, args) => { if (args.IsComplete) ScheduleRescan(AppsSource); };
            _catalog.PackageUpdating += (_, args) => { if (args.IsComplete) ScheduleRescan(AppsSource); };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ストアアプリの変更を見張れません。");
        }

        lock (_lock)
        {
            if (_missingFolders.Count > 0 && !_stopping.IsCancellationRequested)
                _missingFolderTimer = TimeProvider.System.CreateTimer(_ => CheckMissingFolders(), null, MissingFolderCheckInterval, MissingFolderCheckInterval);
        }
    }

    /// <summary>
    /// まだ無かったフォルダができていれば、見張りを始めて読み直す。
    /// </summary>
    private void CheckMissingFolders()
    {
        List<(string Folder, bool Recursive, string Source)> appeared;
        lock (_lock)
        {
            if (_stopping.IsCancellationRequested)
                return;
            appeared = _missingFolders.Where(missing => Directory.Exists(missing.Folder)).ToList();
            foreach (var folder in appeared)
                _missingFolders.Remove(folder);
            if (_missingFolders.Count == 0)
                _missingFolderTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        foreach (var (folder, recursive, source) in appeared)
        {
            Watch(folder, recursive, source);
            ScheduleRescan(source);
        }
    }

    /// <summary>
    /// 索引の元を読み、索引の中身を置き換える。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <returns>置き換え終えたら完了するタスク。</returns>
    private async Task ScanAsync(string source)
    {
        var gate = _scanGates[source];
        try
        {
            await gate.WaitAsync(_stopping.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            var watch = Stopwatch.StartNew();
            var (entries, truncated) = source switch
            {
                AppsSource => (await _sta.RunAsync(AppsFolderScanner.Scan), false),
                DesktopSource => await Task.Run(() => ScanFolders(DesktopFolders(), false), _stopping.Token),
                _ => await Task.Run(() => ScanFolders(_folders, true), _stopping.Token),
            };
            _index.Replace(source, entries);
            _logger.LogInformation("索引を作りました。{Source} {Count} 件 {Elapsed}ms", source, entries.Count, watch.ElapsedMilliseconds);
            if (truncated)
                _logger.LogWarning("フォルダの項目が多すぎるため、{Max} 件で打ち切りました。{Source}", FolderScanner.MaxEntries, source);
        }
        catch (OperationCanceledException)
        {
            // 終了するとき
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "索引を作れませんでした。{Source}", source);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// 複数のフォルダを読む。
    /// </summary>
    /// <param name="folders">フォルダ。</param>
    /// <param name="recursive">下の階層まで読むかどうか。</param>
    /// <returns>読んだ項目と、上限で打ち切ったかどうか。</returns>
    private (IReadOnlyList<IndexEntry> Entries, bool Truncated) ScanFolders(IEnumerable<string> folders, bool recursive)
    {
        var entries = new List<IndexEntry>();
        var truncated = false;
        foreach (var folder in folders)
        {
            var (found, cut) = FolderScanner.Scan(folder, recursive, _stopping.Token);
            entries.AddRange(found);
            truncated |= cut;
        }

        return (entries, truncated);
    }

    /// <summary>
    /// 自分と、すべてのユーザーのデスクトップのフォルダ。
    /// </summary>
    /// <returns>デスクトップのフォルダ。</returns>
    private static IEnumerable<string> DesktopFolders() =>
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        }.Where(path => path.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// フォルダの変更を見張る。
    /// </summary>
    /// <param name="folder">見張るフォルダ。</param>
    /// <param name="recursive">下の階層も見張るかどうか。</param>
    /// <param name="source">変わったときに読み直す、索引の元の名前。</param>
    private void Watch(string folder, bool recursive, string source)
    {
        if (string.IsNullOrEmpty(folder))
            return;

        if (!Directory.Exists(folder))
        {
            // あとから作られることがあるので、できたら見張りを始める
            lock (_lock)
                _missingFolders.Add((folder, recursive, source));
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = recursive,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes,
            };
            FileSystemEventHandler changed = (_, _) => ScheduleRescan(source);
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Changed += changed; // 隠し属性を付けたり外したりしたとき
            watcher.Renamed += (_, _) => ScheduleRescan(source);
            watcher.Error += (_, _) => ScheduleRescan(source); // 変更が多すぎて取りこぼしたときは、まとめて読み直す
            watcher.EnableRaisingEvents = true;
            lock (_lock)
            {
                // 止めた後に準備ができたら、すぐに捨てる
                if (_stopping.IsCancellationRequested)
                {
                    watcher.Dispose();
                    return;
                }

                _watchers.Add(watcher);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _logger.LogWarning("フォルダの変更を見張れません。{Source} {Type}", source, ex.GetType().Name);
        }
    }

    /// <summary>
    /// 少し待ってから索引の元を読み直す。待つ間にまた変われば、そこから待ち直す。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    private void ScheduleRescan(string source)
    {
        CancellationToken token;
        lock (_lock)
        {
            if (_stopping.IsCancellationRequested)
                return;

            if (_pendingRescans.Remove(source, out var previous))
            {
                previous.Cancel();
                previous.Dispose();
            }

            // 別の通知が同時に来て、この待ちを取り消して捨てることがあるので、Token はロックの中で取る
            var delay = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
            _pendingRescans[source] = delay;
            token = delay.Token;
        }

        _ = RescanLaterAsync(source, token);
    }

    /// <summary>
    /// 待ってから読み直す。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <param name="cancellationToken">待ちの取り消し。</param>
    /// <returns>読み直し終えたら完了するタスク。</returns>
    private async Task RescanLaterAsync(string source, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(RescanDelay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ScanAsync(source);
    }

    /// <summary>
    /// 見張りと作業のスレッドを止める。
    /// </summary>
    public void Dispose()
    {
        List<FileSystemWatcher> watchers;
        lock (_lock)
        {
            _stopping.Cancel();
            watchers = [.. _watchers];
            _watchers.Clear();
            _missingFolderTimer?.Dispose();
        }

        foreach (var watcher in watchers)
            watcher.Dispose();
        _sta.Dispose();
    }
}
