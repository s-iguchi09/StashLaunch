using Microsoft.Extensions.Logging.Abstractions;
using R3;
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

    /// <summary>利用者に選んでもらう版。</summary>
    private readonly UpdateOffer _offer = new();

    /// <summary>
    /// 既定の設定で始める。
    /// </summary>
    public PrepareUpdateCommandTests()
    {
        _settings = new SettingsStore(new AppPaths(_directory.FullName), NullLogger<SettingsStore>.Instance);
        _settings.Load();
    }

    /// <summary>3桁目だけが上がった版はダウンロードし、それ以外は勝手にダウンロードせず、選んでもらう。</summary>
    /// <param name="next">新しい版。</param>
    /// <param name="downloads">ダウンロードするかどうか。</param>
    [Theory]
    [InlineData("1.2.4", true)]
    [InlineData("1.3.0", false)]
    [InlineData("2.2.3", false)]
    public async Task 修正だけの版だけをダウンロードする(string next, bool downloads)
    {
        _updater.Next = Version.Parse(next);

        await HandleAsync();

        _updater.Downloaded.Should().Be(downloads ? Version.Parse(next) : null);
        _offer.Current.Value?.Version.Should().Be(Version.Parse(next));
        (_offer.Current.Value is null).Should().Be(downloads);
    }

    /// <summary>飛ばすことにした版と、それより古い版は知らせず、もっと新しい版は知らせる。</summary>
    /// <param name="next">新しい版。</param>
    /// <param name="offers">知らせるかどうか。</param>
    [Theory]
    [InlineData("1.3.0", false)]
    [InlineData("1.4.0", false)]
    [InlineData("1.10.0", true)]
    public async Task 飛ばした版は知らせない(string next, bool offers)
    {
        _settings.Save(new AppSettings { SkippedVersion = "1.4.0" });
        _updater.Next = Version.Parse(next);

        await HandleAsync();

        (_offer.Current.Value is not null).Should().Be(offers);
    }

    /// <summary>新しい版がなければ、何もダウンロードしない。</summary>
    [Fact]
    public async Task 新しい版がなければダウンロードしない()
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

    /// <summary>確かめている間に自動更新を切られたら、ダウンロードしない。</summary>
    [Fact]
    public async Task 確かめている間に切られたらダウンロードしない()
    {
        _updater.Next = new Version(1, 2, 4);
        _updater.OnFind = () => _settings.Save(new AppSettings { AutoUpdate = false });

        await HandleAsync();

        _updater.FindCount.Should().Be(1);
        _updater.Downloaded.Should().BeNull();
    }

    /// <summary>選んでもらう版を置くのと同時に自動更新を切られても、置いたままにしない。</summary>
    [Fact]
    public async Task 置く直前に切られたら知らせない()
    {
        _updater.Next = new Version(1, 3, 0);

        // 切ったことが、置く処理の確かめより後、置き終える前に入ったことにする
        using var subscription = _offer.Current
            .Where(update => update is not null)
            .Subscribe(_ => _settings.Save(new AppSettings { AutoUpdate = false }));

        await HandleAsync();

        _offer.Current.Value.Should().BeNull();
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
        await new PrepareUpdateCommandHandler(_updater, _settings, _offer, NullLogger<PrepareUpdateCommandHandler>.Instance)
            .HandleAsync(new PrepareUpdateCommand(), cancellationToken);

    /// <summary>
    /// 設定のフォルダを消す。
    /// </summary>
    public void Dispose()
    {
        _offer.Dispose();
        _settings.Dispose();
        _directory.Delete(recursive: true);
    }
}
