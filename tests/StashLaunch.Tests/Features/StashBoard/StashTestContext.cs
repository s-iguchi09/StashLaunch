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

    /// <summary>
    /// データベースを作り、ハンドラーを登録する。アイコンの取得はシェルを呼ばないものに差し替える。
    /// </summary>
    public StashTestContext()
    {
        Database = new StashDatabase(Path.Combine(_directory.Path, "stash.db"));
        Database.Initialize();

        var services = new ServiceCollection();
        services.AddSingleton(Database);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IItemLauncher>(Launcher);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddMediator(typeof(StashDatabase).Assembly);
        services.AddTransient<IQueryHandler<GetItemIconQuery, ImageSource?>, NoIconHandler>();
        _services = services.BuildServiceProvider();
    }

    /// <summary>データベース。</summary>
    public StashDatabase Database { get; }

    /// <summary>起動を記録する偽物。</summary>
    public FakeLauncher Launcher { get; } = new();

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

        /// <summary>
        /// 対象を記録する。<see cref="Failure"/> があれば投げる。
        /// </summary>
        public void Launch(string target)
        {
            if (Failure is not null)
                throw Failure;
            Launched.Add(target);
        }
    }

    /// <summary>
    /// アイコンを返さない <see cref="GetItemIconQuery"/> のハンドラー。
    /// </summary>
    private sealed class NoIconHandler : IQueryHandler<GetItemIconQuery, ImageSource?>
    {
        /// <summary>
        /// 常に <see langword="null"/> を返す。
        /// </summary>
        public ValueTask<ImageSource?> HandleAsync(GetItemIconQuery query, CancellationToken cancellationToken) => ValueTask.FromResult<ImageSource?>(null);
    }
}
