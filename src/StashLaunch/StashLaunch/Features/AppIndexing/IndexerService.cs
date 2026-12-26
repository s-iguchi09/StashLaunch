using Microsoft.Extensions.Logging;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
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

    /// <summary>見張れていないフォルダ(まだ無い、消された)ができたかを確かめる間隔。</summary>
    private static readonly TimeSpan MissingFolderCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>変更が続いても、最初の変更からこれだけ経ったら待ち直さずに読み直す長さ(ミリ秒)。</summary>
    private const long MaxRescanWaitMilliseconds = 10_000;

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

    /// <summary>見張るフォルダの一覧。</summary>
    private readonly List<WatchedFolder> _watchedFolders = [];

    /// <summary>読み直しを待っている元ごとの、待ちの取り消し。</summary>
    private readonly Dictionary<string, CancellationTokenSource> _pendingRescans = [];

    /// <summary>読み直しを待っている元ごとの、最初に変更を見つけた時刻(Environment.TickCount64)。</summary>
    private readonly Dictionary<string, long> _pendingSince = [];

    /// <summary>読み直しを待ち終え、前の読み込みが終わるのを待っている元。同じ元の読み直しを重ねて積まないために使う。</summary>
    private readonly HashSet<string> _queuedScans = [];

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

    /// <summary>見張れていないフォルダを確かめるタイマー。</summary>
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
    /// 指定のフォルダを入れ替え、見張り直して読み直す。待たずに戻る。設定でフォルダを変えたときに呼ぶ。
    /// </summary>
    /// <param name="folders">新しい指定のフォルダ。</param>
    public void UpdateFolders(IReadOnlyList<string> folders)
    {
        var next = folders.Where(Path.IsPathFullyQualified).ToList();
        List<FileSystemWatcher> removed;
        lock (_lock)
        {
            if (_stopping.IsCancellationRequested)
                return;

            _folders = next;
            var old = _watchedFolders.Where(folder => folder.Source == FoldersSource).ToList();
            removed = old.Select(folder => folder.Watcher).OfType<FileSystemWatcher>().ToList();
            foreach (var folder in old)
            {
                folder.Watcher = null;
                _watchedFolders.Remove(folder);
            }

            foreach (var folder in next)
                _watchedFolders.Add(new(folder, true, FoldersSource));
        }

        foreach (var watcher in removed)
            watcher.Dispose();

        // 見張りより先に読むと、その間にできたファイルを取りこぼすので、見張りを始めてから読む
        _ = Task.Run(async () =>
        {
            EnsureWatchers(rescan: false, FoldersSource);
            await ScanAsync(FoldersSource);
        });
    }

    /// <summary>
    /// 索引の元ごとに、見張りを始めてから索引を作り始める。見張りより先に読むと、その間にできたファイルを取りこぼすため。
    /// </summary>
    /// <remarks>
    /// 応答の遅いネットワークのフォルダが、ほかの元の見張りと読み込みを待たせないよう、元ごとに別のスレッドで進める。
    /// </remarks>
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

        foreach (var source in (string[])[AppsSource, DesktopSource, FoldersSource])
            _ = Task.Run(() => WatchAndScanAsync(source));
    }

    /// <summary>
    /// 1 つの索引の元の見張りを始めてから、その元を読む。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <returns>読み終えたら完了するタスク。</returns>
    private async Task WatchAndScanAsync(string source)
    {
        try
        {
            EnsureWatchers(rescan: false, source);
            if (source == AppsSource)
                WatchPackages();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "フォルダの変更の見張りを始められませんでした。{Source}", source);
        }

        await ScanAsync(source);
    }

    /// <summary>
    /// ストアアプリを入れたり消したりしたら、アプリの一覧を読み直すようにする。
    /// </summary>
    private void WatchPackages()
    {
        try
        {
            var catalog = PackageCatalog.OpenForCurrentUser();
            catalog.PackageInstalling += (_, args) => { if (args.IsComplete) ScheduleRescan(AppsSource); };
            catalog.PackageUninstalling += (_, args) => { if (args.IsComplete) ScheduleRescan(AppsSource); };
            catalog.PackageUpdating += (_, args) => { if (args.IsComplete) ScheduleRescan(AppsSource); };
            _catalog = catalog;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ストアアプリの変更を見張れません。");
        }
    }

    /// <summary>
    /// 見張るフォルダを一覧に足し、まだ無いフォルダや消されたフォルダを確かめ続けるタイマーを始める。見張り自体は元ごとに始める。
    /// </summary>
    private void WatchAll()
    {
        AddWatchedFolder(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), true, AppsSource);
        AddWatchedFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), true, AppsSource);
        foreach (var desktop in DesktopFolders())
            AddWatchedFolder(desktop, false, DesktopSource);
        lock (_lock)
        {
            // 指定のフォルダは、一覧を読むところから同じロックの中で足す。設定で入れ替えた後に、前の一覧のフォルダを足さないため。
            // 入れ替えで足し済みのフォルダは足さない
            foreach (var folder in _folders)
            {
                if (!_watchedFolders.Any(item => item.Source == FoldersSource && item.Folder == folder))
                    _watchedFolders.Add(new(folder, true, FoldersSource));
            }

            // まだ無いフォルダや、見張りの途中で消されたフォルダを、あとから見張れるように確かめ続ける
            if (!_stopping.IsCancellationRequested)
                _missingFolderTimer = TimeProvider.System.CreateTimer(_ => EnsureWatchers(rescan: true), null, MissingFolderCheckInterval, MissingFolderCheckInterval);
        }
    }

    /// <summary>
    /// 見張るフォルダを一覧に足す。見張りは <see cref="EnsureWatchers"/> で始める。
    /// </summary>
    /// <param name="folder">見張るフォルダ。</param>
    /// <param name="recursive">下の階層も見張るかどうか。</param>
    /// <param name="source">変わったときに読み直す、索引の元の名前。</param>
    private void AddWatchedFolder(string folder, bool recursive, string source)
    {
        if (string.IsNullOrEmpty(folder))
            return;
        lock (_lock)
            _watchedFolders.Add(new(folder, recursive, source));
    }

    /// <summary>
    /// 見張れていないフォルダのうち、あるものの見張りを始める。
    /// </summary>
    /// <remarks>
    /// ネットワークのフォルダは、あるかを確かめるだけでも遅いことがある。ロックの外で確かめ、ほかの処理を待たせない。
    /// </remarks>
    /// <param name="rescan">見張りを始めたら、その元を読み直すかどうか。初めの 1 回は、このあとその元を読むので読み直さない。</param>
    /// <param name="source">確かめる索引の元の名前。<see langword="null"/> なら全部。</param>
    internal void EnsureWatchers(bool rescan, string? source = null)
    {
        // 初めの 1 回は、まだ何も見張っていない
        if (rescan)
            DropStaleWatchers(source);

        List<WatchedFolder> unwatched;
        lock (_lock)
        {
            if (_stopping.IsCancellationRequested)
                return;
            unwatched = _watchedFolders.Where(folder => folder.Watcher is null && (source is null || folder.Source == source)).ToList();
        }

        foreach (var folder in unwatched)
        {
            if (!Directory.Exists(folder.Folder))
                continue;

            // 見張りを始めた後に調べると、その間に作り直されたことに気付けないので、先に調べる
            var id = GetLocalFolderId(folder.Folder);
            if (CreateWatcher(folder) is not { } watcher)
                continue;

            lock (_lock)
            {
                // 止めた後に準備ができたら、すぐに捨てる
                if (_stopping.IsCancellationRequested)
                {
                    watcher.Dispose();
                    return;
                }

                // 確かめている間に、重なった別の確認が先に見張りを始めていたり、設定で一覧から外されたりしたら、こちらは捨てる
                if (folder.Watcher is not null || !_watchedFolders.Contains(folder))
                {
                    watcher.Dispose();
                    continue;
                }

                folder.Watcher = watcher;
                folder.FolderId = id;
            }

            if (rescan)
                ScheduleRescan(folder.Source);
        }
    }

    /// <summary>
    /// 見張っているフォルダが無くなったり、別のフォルダに替わったりしていれば、見張りを捨てて読み直す。
    /// </summary>
    /// <remarks>
    /// 見張りはフォルダそのものに付くので、フォルダの名前を変えると、知らせもエラーも出ないまま、名前の変わったフォルダを見張り続ける。
    /// </remarks>
    /// <param name="source">確かめる索引の元の名前。<see langword="null"/> なら全部。</param>
    private void DropStaleWatchers(string? source)
    {
        List<(WatchedFolder Folder, FileSystemWatcher Watcher, (uint, ulong)? Id)> watched;
        lock (_lock)
        {
            watched = _watchedFolders
                .Where(folder => folder.Watcher is not null && (source is null || folder.Source == source))
                .Select(folder => (folder, folder.Watcher!, folder.FolderId))
                .ToList();
        }

        // ネットワークのフォルダは遅いことがあるので、ロックの外で確かめる
        foreach (var (folder, watcher, id) in watched)
        {
            var isSame = Directory.Exists(folder.Folder)
                && (id is null || GetLocalFolderId(folder.Folder) is not { } current || current == id);
            if (!isSame && DropWatcher(folder, watcher))
                ScheduleRescan(folder.Source);
        }
    }

    /// <summary>
    /// この PC の中のフォルダを見分ける番号を調べる。
    /// </summary>
    /// <param name="folder">フォルダ。</param>
    /// <returns>番号。調べられないときと、番号が変わらないとは限らないネットワークの場所では <see langword="null"/>。</returns>
    private static (uint, ulong)? GetLocalFolderId(string folder) =>
        IsRemote(folder) ? null : Kernel32.GetFolderId(folder);

    /// <summary>
    /// 見張りがエラーを知らせたときに、読み直しを予約し、止まった見張りを捨てる。<see cref="EnsureWatchers"/> が見張り直す。
    /// </summary>
    /// <param name="folder">見張るフォルダ。</param>
    /// <param name="watcher">エラーを知らせた見張り。</param>
    /// <param name="error">エラー。</param>
    private void OnWatcherError(WatchedFolder folder, FileSystemWatcher watcher, Exception error)
    {
        // 変更が多すぎて取りこぼしたときも、見張りが止まったときも、まとめて読み直す
        ScheduleRescan(folder.Source);
        if (IsStopped(error) || !Directory.Exists(folder.Folder))
            DropWatcher(folder, watcher);
    }

    /// <summary>
    /// エラーを知らせた見張りが、もう動いていないかを調べる。
    /// </summary>
    /// <param name="error">エラー。</param>
    /// <returns>止まっていれば <see langword="true"/>。変更が多すぎて取りこぼしただけなら、見張りは続いている。</returns>
    internal static bool IsStopped(Exception error) => error is not InternalBufferOverflowException;

    /// <summary>
    /// 見張りを捨てる。
    /// </summary>
    /// <param name="folder">見張るフォルダ。</param>
    /// <param name="watcher">捨てる見張り。</param>
    /// <returns>捨てたら <see langword="true"/>。先に別の見張りに替わっていれば <see langword="false"/>。</returns>
    private bool DropWatcher(WatchedFolder folder, FileSystemWatcher watcher)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(folder.Watcher, watcher))
                return false;
            folder.Watcher = null;
        }

        watcher.Dispose();
        return true;
    }

    /// <summary>
    /// 索引の元を読み、索引の中身を置き換える。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <param name="queued">予約した読み直しなら <see langword="true"/>。始めるときに予約の印を外す。</param>
    /// <returns>置き換え終えたら完了するタスク。</returns>
    private async Task ScanAsync(string source, bool queued = false)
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

        // 読み始めるので、この後に見つけた変更は次の読み直しにする。
        // 初回の読み込みが外すと、後ろで待っている予約の印まで消え、読み直しが重なる
        if (queued)
        {
            lock (_lock)
                _queuedScans.Remove(source);
        }

        try
        {
            var watch = Stopwatch.StartNew();
            var (entries, truncated) = source switch
            {
                AppsSource => (await _sta.RunAsync(AppsFolderScanner.Scan), false),
                DesktopSource => await Task.Run(() => ScanFolders(source, DesktopFolders(), false), _stopping.Token),
                _ => await Task.Run(() => ScanFolders(source, _folders, true), _stopping.Token),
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
    /// 複数のフォルダを読む。つながらないフォルダは、前に読んだ項目を残し、ほかのフォルダは読む。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <param name="folders">フォルダ。</param>
    /// <param name="recursive">下の階層まで読むかどうか。</param>
    /// <returns>読んだ項目と、上限で打ち切ったかどうか。</returns>
    private (IReadOnlyList<IndexEntry> Entries, bool Truncated) ScanFolders(string source, IEnumerable<string> folders, bool recursive)
    {
        var entries = new List<IndexEntry>();
        var read = new List<string>();
        var unread = new List<string>();
        var truncated = false;
        foreach (var folder in folders)
        {
            // ネットワークの場所は、消されたのか一時的につながらないだけなのかを見分けられない。つながれば見張り直して読む
            if (IsRemote(folder) && !Directory.Exists(folder))
            {
                unread.Add(folder);
                continue;
            }

            try
            {
                var (found, cut) = FolderScanner.Scan(folder, recursive, _stopping.Token);
                entries.AddRange(found);
                read.Add(folder);
                truncated |= cut;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("フォルダを最後まで読めませんでした。{Source} {Type} 0x{HResult:X8}", source, ex.GetType().Name, ex.HResult);
                unread.Add(folder);
            }
        }

        foreach (var folder in unread)
            entries.AddRange(PreviousEntries(source, folder, read));

        // 上と下のフォルダの両方を指定していると、同じ項目が重なる。残したものを次も引き継ぐので、除かないと読み直すたびに増える
        return (entries.DistinctBy(entry => entry.Target, StringComparer.OrdinalIgnoreCase).ToList(), truncated);
    }

    /// <summary>
    /// 前に読んだ項目のうち、読めなかったフォルダの中のものを返す。その下に読み直せたフォルダがあれば、その中のものは除く。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <param name="folder">読めなかったフォルダ。</param>
    /// <param name="read">読み直せたフォルダ。</param>
    /// <returns>前に読んだ項目。</returns>
    private List<IndexEntry> PreviousEntries(string source, string folder, IEnumerable<string> read)
    {
        var prefix = FolderScanner.WithSeparator(folder);
        var refreshed = read.Select(FolderScanner.WithSeparator).Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        return _index.EntriesOf(source)
            .Where(entry => entry.Target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && !refreshed.Any(path => entry.Target.StartsWith(path, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// フォルダがネットワークの場所にあるかを調べる。ネットワークには問い合わせない。
    /// </summary>
    /// <param name="folder">フォルダ。</param>
    /// <returns>ネットワークの場所なら <see langword="true"/>。</returns>
    internal static bool IsRemote(string folder)
    {
        // 「\\?\C:\Tools」のような書き方は、サーバーの名前と同じ「\\」で始まるが、この PC の中の場所を指す
        const string extendedPrefix = @"\\?\";
        if (folder.StartsWith(extendedPrefix, StringComparison.Ordinal) && !folder.StartsWith(extendedPrefix + @"UNC\", StringComparison.OrdinalIgnoreCase))
            folder = folder[extendedPrefix.Length..];
        return new StashItem(0, 0, StashItemKind.Folder, folder, string.Empty, 0).IsRemote;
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
    /// フォルダの変更の見張りを作る。
    /// </summary>
    /// <param name="folder">見張るフォルダ。</param>
    /// <returns>見張り。作れなければ <see langword="null"/>。</returns>
    private FileSystemWatcher? CreateWatcher(WatchedFolder folder)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(folder.Folder)
            {
                IncludeSubdirectories = folder.Recursive,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes,
            };
            var source = folder.Source;
            FileSystemEventHandler changed = (_, _) => ScheduleRescan(source);
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Changed += changed; // 隠し属性を付けたり外したりしたとき
            watcher.Renamed += (_, _) => ScheduleRescan(source);
            var created = watcher;
            watcher.Error += (_, args) => OnWatcherError(folder, created, args.GetException());
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            watcher?.Dispose();
            _logger.LogWarning("フォルダの変更を見張れません。{Source} {Type}", folder.Source, ex.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// 少し待ってから索引の元を読み直す。待つ間にまた変われば、そこから待ち直す。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    private void ScheduleRescan(string source)
    {
        CancellationToken token;
        var wait = RescanDelay;
        lock (_lock)
        {
            if (_stopping.IsCancellationRequested)
                return;

            var now = Environment.TickCount64;
            if (_pendingRescans.TryGetValue(source, out var previous))
            {
                // 変更が止まらないフォルダがあっても、同じ元のほかの変更をいつまでも待たせない
                var remaining = MaxRescanWaitMilliseconds - (now - _pendingSince[source]);
                if (remaining <= 0)
                    return;

                // 待ち直しても、最初の変更から上限の長さを超えないようにする
                wait = TimeSpan.FromMilliseconds(Math.Min(RescanDelay.TotalMilliseconds, remaining));

                _pendingRescans.Remove(source);
                previous.Cancel();
                previous.Dispose();
            }
            else
            {
                _pendingSince[source] = now;
            }

            // 別の通知が同時に来て、この待ちを取り消して捨てることがあるので、Token はロックの中で取る
            var delay = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
            _pendingRescans[source] = delay;
            token = delay.Token;
        }

        _ = RescanLaterAsync(source, wait, token);
    }

    /// <summary>
    /// 待ってから読み直す。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <param name="wait">待つ長さ。</param>
    /// <param name="cancellationToken">待ちの取り消し。</param>
    /// <returns>読み直し終えたら完了するタスク。</returns>
    private async Task RescanLaterAsync(string source, TimeSpan wait, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(wait, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (_lock)
        {
            // 待ち終えたので、次の変更は新しい待ちにする。置き換えられていれば、新しい待ちに読み直しを任せる
            if (!_pendingRescans.TryGetValue(source, out var pending) || pending.Token != cancellationToken)
                return;
            _pendingRescans.Remove(source);
            _pendingSince.Remove(source);
            pending.Dispose();

            // 同じ元の読み直しがまだ始まらずに待っていれば、それが今の内容を読むので重ねない
            if (!_queuedScans.Add(source))
                return;
        }

        await ScanAsync(source, queued: true);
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
            watchers = _watchedFolders.Select(folder => folder.Watcher).OfType<FileSystemWatcher>().ToList();
            foreach (var folder in _watchedFolders)
                folder.Watcher = null;
            _missingFolderTimer?.Dispose();
        }

        foreach (var watcher in watchers)
            watcher.Dispose();
        _sta.Dispose();
    }

    /// <summary>
    /// 見張るフォルダ 1 つ。
    /// </summary>
    /// <param name="folder">フォルダ。</param>
    /// <param name="recursive">下の階層も見張るかどうか。</param>
    /// <param name="source">変わったときに読み直す、索引の元の名前。</param>
    private sealed class WatchedFolder(string folder, bool recursive, string source)
    {
        /// <summary>フォルダ。</summary>
        public string Folder { get; } = folder;

        /// <summary>下の階層も見張るかどうか。</summary>
        public bool Recursive { get; } = recursive;

        /// <summary>変わったときに読み直す、索引の元の名前。</summary>
        public string Source { get; } = source;

        /// <summary>見張り。見張れていなければ <see langword="null"/>。ロックの中で読み書きする。</summary>
        public FileSystemWatcher? Watcher { get; set; }

        /// <summary>見張りを始めたときの、フォルダを見分ける番号。わからなければ <see langword="null"/>。ロックの中で読み書きする。</summary>
        public (uint, ulong)? FolderId { get; set; }
    }
}
