using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Features.Updating;
using StashLaunch.Shared;
using StashLaunch.Shared.Mediator;
using System.IO;
using System.Net.Http;

namespace StashLaunch.Tests.Features.Updating;

/// <summary>
/// 利用者が更新のしかたを選んだときの処理のテスト。
/// </summary>
public sealed class OfferedUpdateCommandTests : IDisposable
{
    /// <summary>更新の偽物。</summary>
    private readonly FakeUpdater _updater = new();

    /// <summary>利用者に選んでもらう版。</summary>
    private readonly UpdateOffer _offer = new();

    /// <summary>設定の保存を受けるもの。</summary>
    private readonly FakeMediator _mediator = new();

    /// <summary>
    /// 版 1.3.0 を選んでもらっている状態で始める。
    /// </summary>
    public OfferedUpdateCommandTests() => _offer.Current.Value = new AvailableUpdate(new Version(1, 3, 0), null);

    /// <summary>どちらを選んでもダウンロードし、「今すぐ」なら終了した後の入れ替えを頼み、「次に起動したとき」なら選んだ版を設定に書く。</summary>
    /// <param name="now">今すぐ更新するかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 選んだ版をダウンロードする(bool now)
    {
        (await DownloadAsync(now)).Should().BeTrue();

        _updater.Downloaded.Should().Be(new Version(1, 3, 0));
        _updater.AppliedAfterExit.Should().Be(now ? new Version(1, 3, 0) : null);
        _mediator.Settings.ApprovedVersion.Should().Be(now ? null : "1.3.0");
        _offer.Current.Value.Should().BeNull();
    }

    /// <summary>ダウンロードに失敗したら、入れ替えを頼まず、もう一度選べるようにする。</summary>
    [Fact]
    public async Task ダウンロードに失敗したらもう一度選べる()
    {
        _updater.DownloadFailure = new HttpRequestException("失敗");

        await FluentActions.Awaiting(() => DownloadAsync(now: true)).Should().ThrowAsync<HttpRequestException>();

        _updater.AppliedAfterExit.Should().BeNull();
        _offer.Current.Value.Should().NotBeNull();
    }

    /// <summary>次に起動したときに更新することを設定に書けなければ、失敗として知らせ、もう一度選べるようにする。</summary>
    [Fact]
    public async Task 選んだことを保存できなければもう一度選べる()
    {
        _mediator.CanSave = false;

        await FluentActions.Awaiting(() => DownloadAsync(now: false)).Should().ThrowAsync<IOException>();

        _offer.Current.Value.Should().NotBeNull();
    }

    /// <summary>ダウンロードしている間に設定のファイルを手で書き換えて自動更新を切ったら、選んだことを保存したときにわかり、更新したことにしない。</summary>
    [Fact]
    public async Task 保存したときに切られていたら更新しない()
    {
        var directory = Directory.CreateTempSubdirectory("StashLaunchTests");
        try
        {
            var paths = new AppPaths(directory.FullName);
            using var store = new SettingsStore(paths, NullLogger<SettingsStore>.Instance);
            store.Load();
            _mediator.Store = store;

            // 常駐しているときと同じく、自動更新を切った知らせで、選んでもらう版をなしにする
            using var subscription = store.Changed
                .Where(settings => !settings.AutoUpdate)
                .Subscribe(_ => _offer.Current.Value = null);
            _updater.OnDownload = () => File.WriteAllText(paths.SettingsFile, """{ "autoUpdate": false }""");

            (await DownloadAsync(now: false)).Should().BeFalse();

            SettingsStore.ReadBeforeStart(paths)!.ApprovedVersion.Should().BeNull();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>ダウンロードしている間に自動の更新を切られたら、入れ替えを頼まず、次に起動したときにも入れ替えない。</summary>
    /// <param name="now">今すぐ更新するかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ダウンロードの途中で切られたら更新しない(bool now)
    {
        _updater.OnDownload = () => _offer.Current.Value = null;

        (await DownloadAsync(now)).Should().BeFalse();

        _updater.AppliedAfterExit.Should().BeNull();
        _mediator.Settings.ApprovedVersion.Should().BeNull();
    }

    /// <summary>次に起動したときに更新することを選び、入れ替えに失敗した版も、飛ばしたら入れ替えないようにする。</summary>
    [Fact]
    public async Task 飛ばしたら選んだことも取り消す()
    {
        var update = _offer.Current.Value;
        await DownloadAsync(now: false);
        _offer.Current.Value = update;

        await SkipAsync();

        _mediator.Settings.ApprovedVersion.Should().BeNull();
    }

    /// <summary>飛ばすと、版を設定に書き、選んでもらうのをやめる。保存できなければ結果で知らせ、もう一度選べるようにする。</summary>
    /// <param name="canSave">保存できるかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 飛ばす版を設定に書く(bool canSave)
    {
        _mediator.CanSave = canSave;

        var saved = await SkipAsync();

        saved.Should().Be(canSave);
        _mediator.Settings.SkippedVersion.Should().Be(canSave ? "1.3.0" : null);
        (_offer.Current.Value is null).Should().Be(canSave);
    }

    /// <summary>
    /// 選んだ版のダウンロードを処理する。
    /// </summary>
    /// <param name="now">今すぐ更新するかどうか。</param>
    /// <returns>ダウンロードしたかどうか。</returns>
    private async Task<bool> DownloadAsync(bool now) =>
        await new DownloadOfferedUpdateCommandHandler(_updater, _offer, _mediator, NullLogger<DownloadOfferedUpdateCommandHandler>.Instance)
            .HandleAsync(new DownloadOfferedUpdateCommand(now), default);

    /// <summary>
    /// 版を飛ばす要求を処理する。
    /// </summary>
    /// <returns>保存できたかどうか。</returns>
    private async Task<bool> SkipAsync() =>
        await new SkipOfferedUpdateCommandHandler(_offer, _mediator, NullLogger<SkipOfferedUpdateCommandHandler>.Instance)
            .HandleAsync(new SkipOfferedUpdateCommand(), default);

    /// <summary>
    /// 選んでもらう版の流れを閉じる。
    /// </summary>
    public void Dispose() => _offer.Dispose();

    /// <summary>
    /// 設定の保存だけを受ける、要求の送り先の偽物。
    /// </summary>
    private sealed class FakeMediator : IMediator
    {
        /// <summary>保存できるかどうか。</summary>
        public bool CanSave { get; set; } = true;

        /// <summary>本物の設定に保存するときの保存先。なければ <see cref="Settings"/> だけを変える。</summary>
        public SettingsStore? Store { get; set; }

        /// <summary>変えた設定。</summary>
        public AppSettings Settings { get; private set; } = new();

        /// <summary>
        /// 設定の変更を当てる。
        /// </summary>
        /// <typeparam name="T">結果の型。</typeparam>
        /// <param name="command">要求。</param>
        /// <param name="cancellationToken">中断の通知。</param>
        /// <returns>保存できるかどうか。</returns>
        public ValueTask<T> SendAsync<T>(ICommand<T> command, CancellationToken cancellationToken = default)
        {
            if (Store is not null)
                return (ValueTask<T>)(object)new SaveSettingsCommandHandler(Store).HandleAsync((SaveSettingsCommand)(object)command, cancellationToken);

            if (CanSave)
                Settings = ((SaveSettingsCommand)(object)command).Change(Settings);
            return ValueTask.FromResult((T)(object)CanSave);
        }

        /// <summary>
        /// 使わない。
        /// </summary>
        /// <typeparam name="T">結果の型。</typeparam>
        /// <param name="query">要求。</param>
        /// <param name="cancellationToken">中断の通知。</param>
        /// <returns>返さない。</returns>
        public ValueTask<T> QueryAsync<T>(IQuery<T> query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
