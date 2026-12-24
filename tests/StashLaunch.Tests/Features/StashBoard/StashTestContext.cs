using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.IO;
using System.Windows.Media;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// 一時フォルダのデータベースと、本物のハンドラーをつないだテスト用の環境。
/// </summary>
internal sealed class StashTestContext : IDisposable
{
    /// <summary>一時フォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>サービス。</summary>
    private readonly ServiceProvider _services;

    /// <summary>項目を読み込んだ回数。</summary>
    private int _loadCount;

    /// <summary>
    /// データベースを作り、ハンドラーを登録する。アイコンの取得はシェルを呼ばないものに差し替える。
    /// </summary>
    /// <param name="file">使うデータベースのファイル。初めて使うときに開く。省くと、一時フォルダに新しく作って開いておく。</param>
    public StashTestContext(string? file = null)
    {
        Database = new StashDatabase(file ?? Path.Combine(_directory.Path, "stash.db"));
        if (file is null)
            Database.Initialize();

        var services = new ServiceCollection();
        services.AddSingleton(Database);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Index);
        services.AddSingleton<IItemLauncher>(Launcher);
        services.AddSingleton<StashLaunch.Features.EasyRegister.IClipboardReader>(Clipboard);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddMediator(typeof(StashDatabase).Assembly);
        services.AddTransient<IQueryHandler<GetItemIconQuery, ImageSource?>, FakeIconHandler>();
        services.AddSingleton<Func<StashItem, Task<ImageSource?>>>(item => LoadIcon(item));
        services.AddTransient<IQueryHandler<GetTabItemsQuery, IReadOnlyList<StashItem>>>(
            provider => new CountingLoadHandler(new GetTabItemsQueryHandler(Database), () => Interlocked.Increment(ref _loadCount)));
        _services = services.BuildServiceProvider();
    }

    /// <summary>データベース。</summary>
    public StashDatabase Database { get; }

    /// <summary>検索の索引。</summary>
    public StashLaunch.Features.AppIndexing.AppIndex Index { get; } = new();

    /// <summary>起動を記録する偽物。</summary>
    public FakeLauncher Launcher { get; } = new();

    /// <summary>クリップボードの偽物。</summary>
    public EasyRegister.FakeClipboard Clipboard { get; } = new([]);

    /// <summary>項目を読み込んだ回数。</summary>
    public int LoadCount => Volatile.Read(ref _loadCount);

    /// <summary>アイコンを返す処理。初めは常に <see langword="null"/> を返す。</summary>
    public Func<StashItem, Task<ImageSource?>> LoadIcon { get; set; } = _ => Task.FromResult<ImageSource?>(null);

    /// <summary>要求の送り先。</summary>
    public IMediator Mediator => _services.GetRequiredService<IMediator>();

    /// <summary>
    /// 一時フォルダにファイルを作る。
    /// </summary>
    /// <param name="name">ファイル名。</param>
    /// <returns>ファイルの絶対パス。</returns>
    public string CreateFile(string name)
    {
        var path = Path.Combine(_directory.Path, name);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    /// <summary>
    /// 一時フォルダにフォルダを作る。
    /// </summary>
    /// <param name="name">フォルダ名。</param>
    /// <returns>フォルダの絶対パス。</returns>
    public string CreateFolder(string name) => Directory.CreateDirectory(Path.Combine(_directory.Path, name)).FullName;

    /// <summary>
    /// 「Stash」タブの項目の対象を、並び順に読む。
    /// </summary>
    /// <returns>対象の一覧。</returns>
    public async Task<List<string>> TargetsAsync() =>
        (await Mediator.QueryAsync(new GetTabItemsQuery(StashDatabase.DefaultTabId))).Select(item => item.Target).ToList();

    /// <summary>
    /// サービスと一時フォルダを破棄する。
    /// </summary>
    public void Dispose()
    {
        _services.Dispose();
        Index.Dispose();
        _directory.Dispose();
    }

    /// <summary>
    /// 起動した対象を記録するだけの <see cref="IItemLauncher"/>。
    /// </summary>
    public sealed class FakeLauncher : IItemLauncher
    {
        /// <summary>起動した対象。</summary>
        public List<string> Launched { get; } = [];

        /// <summary>起動のときに投げる例外。無ければ <see langword="null"/>。</summary>
        public Exception? Failure { get; set; }

        /// <summary>起動の前に呼ぶ処理。起動を待たせるのに使う。無ければ <see langword="null"/>。</summary>
        public Action? BeforeLaunch { get; set; }

        /// <summary>
        /// 対象を記録する。<see cref="Failure"/> があれば投げる。
        /// </summary>
        public void Launch(string target)
        {
            BeforeLaunch?.Invoke();
            if (Failure is not null)
                throw Failure;
            Launched.Add(target);
        }
    }

    /// <summary>
    /// シェルを呼ばず、<see cref="LoadIcon"/> の結果を返す <see cref="GetItemIconQuery"/> のハンドラー。
    /// </summary>
    /// <param name="load">アイコンを返す処理。</param>
    private sealed class FakeIconHandler(Func<StashItem, Task<ImageSource?>> load) : IQueryHandler<GetItemIconQuery, ImageSource?>
    {
        /// <summary>
        /// アイコンを返す。
        /// </summary>
        public ValueTask<ImageSource?> HandleAsync(GetItemIconQuery query, CancellationToken cancellationToken) => new(load(query.Item));
    }

    /// <summary>
    /// 読み込みの回数を数えてから、本物のハンドラーに渡す。
    /// </summary>
    /// <param name="inner">本物のハンドラー。</param>
    /// <param name="onLoad">読み込みのたびに呼ぶ処理。</param>
    private sealed class CountingLoadHandler(GetTabItemsQueryHandler inner, Action onLoad) : IQueryHandler<GetTabItemsQuery, IReadOnlyList<StashItem>>
    {
        /// <summary>
        /// 回数を数え、項目を読む。
        /// </summary>
        public ValueTask<IReadOnlyList<StashItem>> HandleAsync(GetTabItemsQuery query, CancellationToken cancellationToken)
        {
            onLoad();
            return inner.HandleAsync(query, cancellationToken);
        }
    }
}
