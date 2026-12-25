using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.Settings;
using StashLaunch.Features.Updating;
using StashLaunch.Shared;
using System.IO;

namespace StashLaunch.Tests.Features.Updating;

/// <summary>
/// <see cref="PrepareUpdateCommandHandler"/> のテスト。
/// </summary>
public sealed class PrepareUpdateCommandTests : IDisposable
{
    /// <summary>設定を置くフォルダ。</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("StashLaunchTests");

    /// <summary>設定。</summary>
    private readonly SettingsStore _settings;

    /// <summary>更新の偽物。</summary>
    private readonly FakeUpdater _updater = new();

    /// <summary>
    /// 既定の設定で始める。
    /// </summary>
    public PrepareUpdateCommandTests()
    {
        _settings = new SettingsStore(new AppPaths(_directory.FullName), NullLogger<SettingsStore>.Instance);
        _settings.Load();
    }

    /// <summary>3桁目だけが上がった版は取得し、それ以外は勝手に取得しない。</summary>
    /// <param name="next">新しい版。</param>
    /// <param name="downloads">取得するかどうか。</param>
    [Theory]
    [InlineData("1.2.4", true)]
    [InlineData("1.3.0", false)]
    [InlineData("2.2.3", false)]
    public async Task 修正だけの版だけを取得する(string next, bool downloads)
    {
        _updater.Next = Version.Parse(next);

        await HandleAsync();

        _updater.Downloaded.Should().Be(downloads ? Version.Parse(next) : null);
    }

    /// <summary>新しい版が無ければ、何も取得しない。</summary>
    [Fact]
    public async Task 新しい版が無ければ取得しない()
    {
        await HandleAsync();

        _updater.FindCount.Should().Be(1);
        _updater.Downloaded.Should().BeNull();
    }

    /// <summary>自動更新を切っているときは、確かめもしない。</summary>
    [Fact]
    public async Task 自動更新を切っていれば確かめない()
    {
        _settings.Save(new AppSettings { AutoUpdate = false });
        _updater.Next = new Version(1, 2, 4);

        await HandleAsync();

        _updater.FindCount.Should().Be(0);
    }

    /// <summary>設定を読めず、自動更新を切っているかわからないときは、確かめない。</summary>
    [Fact]
    public async Task 設定を読めなければ確かめない()
    {
        File.WriteAllText(Path.Combine(_directory.FullName, "settings.json"), "{ \"autoUpdate\": false, 壊れた設定");
        _settings.Load().Should().BeFalse();
        _updater.Next = new Version(1, 2, 4);

        await HandleAsync();

        _updater.FindCount.Should().Be(0);
    }

    /// <summary>確かめている間に自動更新を切られたら、取得しない。</summary>
    [Fact]
    public async Task 確かめている間に切られたら取得しない()
    {
        _updater.Next = new Version(1, 2, 4);
        _updater.OnFind = () => _settings.Save(new AppSettings { AutoUpdate = false });

        await HandleAsync();

        _updater.FindCount.Should().Be(1);
        _updater.Downloaded.Should().BeNull();
    }

    /// <summary>通信が終わらなくても、終了の通知で待つのをやめる。</summary>
    [Fact]
    public async Task 終了するときは通信を待たない()
    {
        using var cancellation = new CancellationTokenSource();
        _updater.Pending = new TaskCompletionSource<AvailableUpdate?>().Task;
        var handling = HandleAsync(cancellation.Token);

        await cancellation.CancelAsync();

        await FluentActions.Awaiting(() => handling.WaitAsync(TimeSpan.FromSeconds(5))).Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>インストーラーで入れたものでなければ、確かめない。</summary>
    [Fact]
    public async Task インストーラーで入れたものでなければ確かめない()
    {
        _updater.CurrentVersion = null;

        await HandleAsync();

        _updater.FindCount.Should().Be(0);
    }

    /// <summary>
    /// 要求を処理する。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async Task HandleAsync(CancellationToken cancellationToken = default) =>
        await new PrepareUpdateCommandHandler(_updater, _settings, NullLogger<PrepareUpdateCommandHandler>.Instance)
            .HandleAsync(new PrepareUpdateCommand(), cancellationToken);

    /// <summary>
    /// 設定のフォルダを消す。
    /// </summary>
    public void Dispose()
    {
        _settings.Dispose();
        _directory.Delete(recursive: true);
    }

    /// <summary>
    /// 決めた版を返す、更新の偽物。
    /// </summary>
    private sealed class FakeUpdater : IAppUpdater
    {
        /// <summary>今の版。</summary>
        public Version? CurrentVersion { get; set; } = new(1, 2, 3);

        /// <summary>見つかる版。無ければ <see langword="null"/>。</summary>
        public Version? Next { get; set; }

        /// <summary>探している間に行うこと。</summary>
        public Action? OnFind { get; set; }

        /// <summary>探した結果の代わりに返すタスク。終わらない通信を試すのに使う。</summary>
        public Task<AvailableUpdate?>? Pending { get; set; }

        /// <summary>探した回数。</summary>
        public int FindCount { get; private set; }

        /// <summary>取得した版。</summary>
        public Version? Downloaded { get; private set; }

        /// <summary>
        /// 決めた版を返す。
        /// </summary>
        /// <returns>見つかった版。</returns>
        public Task<AvailableUpdate?> FindAsync()
        {
            FindCount++;
            OnFind?.Invoke();
            return Pending ?? Task.FromResult(Next is null ? null : new AvailableUpdate(Next, null));
        }

        /// <summary>
        /// 取得した版を覚える。
        /// </summary>
        /// <param name="update">取得する版。</param>
        /// <param name="cancellationToken">中断の通知。</param>
        /// <returns>完了したタスク。</returns>
        public Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken)
        {
            Downloaded = update.Version;
            return Task.CompletedTask;
        }
    }
}
