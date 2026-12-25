using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.Settings;
using StashLaunch.Features.Updating;
using StashLaunch.Shared.Mediator;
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

    /// <summary>
    /// 版 1.3.0 を選んでもらっている状態で始める。
    /// </summary>
    public OfferedUpdateCommandTests() => _offer.Current.Value = new AvailableUpdate(new Version(1, 3, 0), null);

    /// <summary>どちらを選んでも取得し、「今すぐ」のときだけ、終了した後の入れ替えを頼む。</summary>
    /// <param name="now">今すぐ更新するかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 選んだ版を取得する(bool now)
    {
        await DownloadAsync(now);

        _updater.Downloaded.Should().Be(new Version(1, 3, 0));
        _updater.AppliedAfterExit.Should().Be(now ? new Version(1, 3, 0) : null);
        _offer.Current.Value.Should().BeNull();
    }

    /// <summary>取得に失敗したら、入れ替えを頼まず、もう一度選べるようにする。</summary>
    [Fact]
    public async Task 取得に失敗したらもう一度選べる()
    {
        _updater.DownloadFailure = new HttpRequestException("失敗");

        await FluentActions.Awaiting(() => DownloadAsync(now: true)).Should().ThrowAsync<HttpRequestException>();

        _updater.AppliedAfterExit.Should().BeNull();
        _offer.Current.Value.Should().NotBeNull();
    }

    /// <summary>取得している間に自動の更新を切られたら、入れ替えを頼まず、取得した版も残さない。</summary>
    [Fact]
    public async Task 取得の途中で切られたら更新しない()
    {
        _updater.OnDownload = () => _offer.Current.Value = null;

        (await DownloadAsync(now: true)).Should().BeFalse();

        _updater.AppliedAfterExit.Should().BeNull();
        _updater.Downloaded.Should().BeNull();
    }

    /// <summary>入れ替えに失敗して残っていた版も、飛ばしたら消し、次の起動で入れ替わらないようにする。</summary>
    [Fact]
    public async Task 飛ばしたら取得済みの版も消す()
    {
        var update = _offer.Current.Value;
        await DownloadAsync(now: true);
        _offer.Current.Value = update;

        await SkipAsync(new FakeMediator { CanSave = true });

        _updater.Downloaded.Should().BeNull();
    }

    /// <summary>飛ばすと、版を設定に書き、選んでもらうのをやめる。保存できなかったことは結果で返す。</summary>
    /// <param name="canSave">保存できるかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 飛ばす版を設定に書く(bool canSave)
    {
        var mediator = new FakeMediator { CanSave = canSave };

        var saved = await SkipAsync(mediator);

        saved.Should().Be(canSave);
        mediator.Settings.SkippedVersion.Should().Be("1.3.0");
        _offer.Current.Value.Should().BeNull();
    }

    /// <summary>
    /// 選んだ版の取得を処理する。
    /// </summary>
    /// <param name="now">今すぐ更新するかどうか。</param>
    /// <returns>取得したかどうか。</returns>
    private async Task<bool> DownloadAsync(bool now) =>
        await new DownloadOfferedUpdateCommandHandler(_updater, _offer, NullLogger<DownloadOfferedUpdateCommandHandler>.Instance)
            .HandleAsync(new DownloadOfferedUpdateCommand(now), default);

    /// <summary>
    /// 版を飛ばす要求を処理する。
    /// </summary>
    /// <param name="mediator">設定の保存を受けるもの。</param>
    /// <returns>保存できたかどうか。</returns>
    private async Task<bool> SkipAsync(IMediator mediator) =>
        await new SkipOfferedUpdateCommandHandler(_updater, _offer, mediator, NullLogger<SkipOfferedUpdateCommandHandler>.Instance)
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
        public bool CanSave { get; init; }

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
