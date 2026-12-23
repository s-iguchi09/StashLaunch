using R3;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// 検索の索引。索引の元(アプリの一覧、デスクトップ、指定のフォルダ)ごとに中身を置き換え、まとめた一覧を検索に渡す。
/// </summary>
/// <remarks>
/// 置き換えは索引を作るスレッドで、読み取りは UI スレッドで行う。まとめた一覧は作り直すたびに新しい配列にし、読み手はロックなしで読む。
/// </remarks>
public sealed class AppIndex : IDisposable
{
    /// <summary>索引の元ごとの中身。</summary>
    private readonly Dictionary<string, IReadOnlyList<IndexEntry>> _sources = [];

    /// <summary>置き換えをひとつずつ行うためのロック。</summary>
    private readonly Lock _lock = new();

    /// <summary>中身が変わったことの通知元。</summary>
    private readonly Subject<Unit> _changed = new();

    /// <summary>まとめた一覧。</summary>
    private volatile IReadOnlyList<IndexEntry> _entries = [];

    /// <summary>まとめた一覧。同じ対象は 1 件にしてある。</summary>
    public IReadOnlyList<IndexEntry> Entries => _entries;

    /// <summary>中身が変わった。索引を作るスレッドで通知する。</summary>
    public Observable<Unit> Changed => _changed;

    /// <summary>
    /// 索引の元ひとつの中身を返す。ほかの元と同じ対象も含む。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <returns>中身。まだ作っていなければ空。</returns>
    public IReadOnlyList<IndexEntry> EntriesOf(string source)
    {
        lock (_lock)
            return _sources.GetValueOrDefault(source) ?? [];
    }

    /// <summary>
    /// 索引の元の中身を置き換える。
    /// </summary>
    /// <param name="source">索引の元の名前。</param>
    /// <param name="entries">新しい中身。</param>
    public void Replace(string source, IReadOnlyList<IndexEntry> entries)
    {
        lock (_lock)
        {
            _sources[source] = entries;

            // アプリの一覧とデスクトップの両方にあるショートカットなど、同じ対象は先に見つけたものを残す
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var merged = new List<IndexEntry>();
            foreach (var entry in _sources.OrderBy(pair => pair.Key, StringComparer.Ordinal).SelectMany(pair => pair.Value))
            {
                if (seen.Add(entry.Target))
                    merged.Add(entry);
            }

            _entries = merged;
        }

        _changed.OnNext(Unit.Default);
    }

    /// <summary>
    /// 通知元を破棄する。
    /// </summary>
    public void Dispose() => _changed.Dispose();
}
