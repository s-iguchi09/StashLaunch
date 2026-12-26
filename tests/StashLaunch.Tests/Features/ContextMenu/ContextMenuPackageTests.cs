using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using StashLaunch.Features.ContextMenu;
using System.IO;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// <see cref="ContextMenuPackage"/> が、パッケージと従来の登録を切り替える順番のテスト。
/// </summary>
public sealed class ContextMenuPackageTests : IDisposable
{
    /// <summary>従来の登録を書くレジストリ。</summary>
    private readonly TemporaryRegistry _registry = new();

    /// <summary>パッケージの登録の偽物。</summary>
    private readonly FakeDeployment _deployment = new();

    /// <summary>対象の登録。</summary>
    private readonly ContextMenuPackage _package;

    /// <summary>従来の登録。</summary>
    private readonly ClassicContextMenu _classic;

    /// <summary>
    /// 版 1.0.0.0 のマニフェストを置いたフォルダで始める。
    /// </summary>
    public ContextMenuPackageTests()
    {
        WriteManifest("1.0.0.0");
        _package = new ContextMenuPackage(_registry.Directory.FullName, _deployment, _registry.Root);
        _classic = new ClassicContextMenu(_registry.Directory.FullName, _registry.Root);
    }

    /// <summary>開発者モードならパッケージだけ、そうでなければ従来の登録だけになり、古いとはみなさない。</summary>
    /// <param name="developerMode">開発者モードかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegisterAsync_片方だけに登録する(bool developerMode)
    {
        _deployment.DeveloperMode = developerMode;

        await _package.RegisterAsync(default);

        _deployment.Packages.Should().HaveCount(developerMode ? 1 : 0);
        _classic.IsRegistered().Should().Be(!developerMode);
        _package.IsRegistered().Should().BeTrue();
        _package.IsClassicOnly().Should().Be(!developerMode);
        _package.IsOutdated().Should().BeFalse();
    }

    /// <summary>印を置くフォルダがまだ無くても、出すことにも隠すことにもできる。何度繰り返しても同じになる。</summary>
    [Fact]
    public void SetHidden_フォルダが無くても切り替えられる()
    {
        var marker = Path.Combine(_registry.Directory.FullName, "まだ無い", "contextmenu-hidden");
        var package = new ContextMenuPackage(_registry.Directory.FullName, _deployment, _registry.Root, hiddenMarker: marker);

        package.SetHidden(false);
        package.IsHidden().Should().BeFalse();
        package.SetHidden(true);
        package.SetHidden(true);
        package.IsHidden().Should().BeTrue();
        package.SetHidden(false);
        package.SetHidden(false);
        package.IsHidden().Should().BeFalse();
    }

    /// <summary>従来の登録の後で開発者モードになったら、古いとみなし、登録し直すとパッケージだけになる。</summary>
    [Fact]
    public async Task IsOutdated_開発者モードになったらパッケージへ移す()
    {
        await _package.RegisterAsync(default);
        _deployment.DeveloperMode = true;
        _package.IsOutdated().Should().BeTrue();

        await _package.RegisterAsync(default);

        _deployment.Packages.Should().ContainSingle();
        _classic.IsRegistered().Should().BeFalse();
    }

    /// <summary>パッケージの登録を断られたら従来のメニューに出し、同じ版では試し直さず、版が変われば試し直す。</summary>
    [Fact]
    public async Task RegisterAsync_断られたら従来のメニューに出す()
    {
        _deployment.DeveloperMode = true;
        _deployment.BeforeChange = () => throw new InvalidOperationException("方針で禁止");

        await _package.RegisterAsync(default);

        _package.IsClassicOnly().Should().BeTrue();
        _package.IsOutdated().Should().BeFalse();
        WriteManifest("1.1.0.0");
        _package.IsOutdated().Should().BeTrue();
    }

    /// <summary>前の版の登録が残っているときに失敗したら、前の版のまま使い、二重に出ないよう従来の登録は外す。</summary>
    [Fact]
    public async Task RegisterAsync_前の版が残っていればそのまま使う()
    {
        _deployment.DeveloperMode = true;
        _deployment.Packages.Add(new("old", _package.Directory, IsDirectoryGone: false, new Version(0, 9, 0, 0)));
        _deployment.BeforeChange = () => throw new InvalidOperationException("失敗");

        await _package.RegisterAsync(default);

        _classic.IsRegistered().Should().BeFalse();
        _package.IsRegistered().Should().BeTrue();
    }

    /// <summary>登録は済んだのに処理が戻らなくても、できたとし、二重に出たままにせず、次の起動でもう一度登録しない。</summary>
    [Fact]
    public async Task 登録の処理が戻らなくても二重に出たままにしない()
    {
        _deployment.DeveloperMode = true;
        _deployment.HangsAfterRegister = true;
        var handler = new SetContextMenuEnabledCommandHandler(
            new VisiblePackage(_registry.Directory.FullName, _deployment, _registry.Root),
            NullLogger<SetContextMenuEnabledCommandHandler>.Instance,
            TimeSpan.FromSeconds(2),
            () => false);

        var result = await handler.HandleAsync(new SetContextMenuEnabledCommand(true), default);

        result.Should().Be(new ContextMenuChangeResult(true, string.Empty));
        _classic.IsRegistered().Should().BeFalse();

        // 従来の登録を外す前にアプリが終わった場合
        _classic.Register();
        _package.IsOutdated().Should().BeTrue();
        await _package.RegisterAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
        _classic.IsRegistered().Should().BeFalse();
        _deployment.RegisterCount.Should().Be(1);
    }

    /// <summary>開発者モードがオフで、パッケージを外す処理が時間切れの後に終わっても、従来のメニューの項目は残る。</summary>
    [Fact]
    public async Task 外す処理が後から終わっても項目が消えない()
    {
        var removed = new TaskCompletionSource();
        _deployment.BeforeRemove = removed.Task;
        _deployment.Packages.Add(new("own", _package.Directory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        _package.IsOutdated().Should().BeTrue();
        var handler = new SetContextMenuEnabledCommandHandler(
            new VisiblePackage(_registry.Directory.FullName, _deployment, _registry.Root),
            NullLogger<SetContextMenuEnabledCommandHandler>.Instance,
            TimeSpan.FromSeconds(2),
            () => false);

        var result = await handler.HandleAsync(new SetContextMenuEnabledCommand(true), default);
        removed.SetResult();

        result.Should().Be(new ContextMenuChangeResult(true, string.Empty, IsClassicOnly: true));
        SpinWait.SpinUntil(() => _deployment.Find().Count == 0, TimeSpan.FromSeconds(5)).Should().BeTrue();
        _classic.IsRegistered().Should().BeTrue();
        _package.IsOutdated().Should().BeFalse();
    }

    /// <summary>パッケージを外している途中で開発者モードになっても、これから消えるパッケージを当てにせず、従来の登録を残す。</summary>
    [Fact]
    public async Task 外している途中で開発者モードになっても項目が消えない()
    {
        var removed = new TaskCompletionSource();
        _deployment.BeforeRemove = removed.Task;
        _deployment.Packages.Add(new("own", _package.Directory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        var change = _package.RegisterAsync(default);
        _deployment.DeveloperMode = true;

        _package.SettleRegistration().Should().BeTrue();
        _package.IsClassicOnly().Should().BeTrue();
        await _package.RegisterAsync(default);
        _classic.IsRegistered().Should().BeTrue();

        removed.SetResult();
        await change;
        _classic.IsRegistered().Should().BeTrue();
        _package.IsOutdated().Should().BeTrue();
        await _package.RegisterAsync(default);
        _deployment.Packages.Should().ContainSingle();
        _classic.IsRegistered().Should().BeFalse();
    }

    /// <summary>断られた版では、ほかのフォルダのパッケージを外せずに登録し直しても、パッケージの登録は試し直さない。</summary>
    [Fact]
    public async Task RegisterAsync_断られた版では試し直さない()
    {
        _deployment.DeveloperMode = true;
        _deployment.Packages.Add(new("other", AppContext.BaseDirectory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        _deployment.BeforeChange = () => throw new InvalidOperationException("方針で禁止");
        await _package.RegisterAsync(default);
        _package.IsOutdated().Should().BeTrue();

        await _package.RegisterAsync(default);

        _deployment.RegisterCount.Should().Be(1);
        _classic.IsRegistered().Should().BeTrue();
    }

    /// <summary>ほかのフォルダで断られた記録では、このフォルダのパッケージの登録をあきらめない。</summary>
    [Fact]
    public async Task RegisterAsync_ほかのフォルダで断られていても試す()
    {
        var other = new ClassicContextMenu(AppContext.BaseDirectory, _registry.Root);
        other.Register();
        other.SetRefusedVersion(new Version(1, 0, 0, 0));
        _deployment.DeveloperMode = true;

        await _package.RegisterAsync(default);

        _deployment.Packages.Should().ContainSingle();
        _classic.IsRegistered().Should().BeFalse();
    }

    /// <summary>外す処理が重なり、後のものが先に失敗しても、前のものが終わるまでは従来の登録を残す。</summary>
    [Fact]
    public async Task 外す処理が重なっても項目が消えない()
    {
        var removed = new TaskCompletionSource();
        _deployment.BeforeRemove = removed.Task;
        _deployment.Packages.Add(new("own", _package.Directory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        var change = _package.RegisterAsync(default);
        _deployment.BeforeChange = () => throw new InvalidOperationException("失敗");
        await _package.RegisterAsync(default);
        _deployment.BeforeChange = null;
        _deployment.DeveloperMode = true;

        await _package.RegisterAsync(default);
        removed.SetResult();
        await change;

        _classic.IsRegistered().Should().BeTrue();
        _package.IsOutdated().Should().BeTrue();
    }

    /// <summary>まだあるほかのフォルダの従来の登録は、無くなったフォルダのパッケージが残っていても、奪わない。</summary>
    [Fact]
    public void IsOutdated_ほかのフォルダの従来の登録は奪わない()
    {
        new ClassicContextMenu(AppContext.BaseDirectory, _registry.Root).Register();
        _deployment.Packages.Add(new("gone", null, IsDirectoryGone: true, new Version(1, 0, 0, 0)));

        _package.IsOutdated().Should().BeFalse();
    }

    /// <summary>起動時の登録し直しで、登録は済んだのに処理が戻らなくても、二重に出たままにしない。</summary>
    [Fact]
    public async Task 起動時の登録し直しが戻らなくても二重に出たままにしない()
    {
        _deployment.DeveloperMode = true;
        _deployment.HangsAfterRegister = true;
        _deployment.Packages.Add(new("own", _package.Directory, IsDirectoryGone: false, new Version(0, 9, 0, 0)));
        var handler = new RefreshContextMenuPackageCommandHandler(
            new VisiblePackage(_registry.Directory.FullName, _deployment, _registry.Root),
            NullLogger<RefreshContextMenuPackageCommandHandler>.Instance,
            TimeSpan.FromSeconds(2),
            () => false);

        await handler.HandleAsync(new RefreshContextMenuPackageCommand(), default);

        _classic.IsRegistered().Should().BeFalse();
        _package.IsOutdated().Should().BeFalse();
    }

    /// <summary>前のパッケージを外せなくても、従来のメニューには出せたとする。</summary>
    [Fact]
    public async Task RegisterAsync_前のパッケージを外せなくても先へ進む()
    {
        _deployment.Packages.Add(new("old", AppContext.BaseDirectory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        _deployment.BeforeChange = () => throw new InvalidOperationException("失敗");

        await _package.RegisterAsync(default);

        _package.IsClassicOnly().Should().BeTrue();
    }

    /// <summary>切り替えの途中で止まっても項目は消えず、次の起動で登録し直すと、片方だけになる。</summary>
    /// <param name="developerMode">開発者モードかどうか。</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegisterAsync_途中で止まっても次で直る(bool developerMode)
    {
        _deployment.DeveloperMode = developerMode;
        _deployment.Packages.Add(new("own", developerMode ? null : _package.Directory, developerMode, new Version(1, 0, 0, 0)));
        _deployment.BeforeChange = () => throw new OperationCanceledException();
        await FluentActions.Awaiting(() => _package.RegisterAsync(default)).Should().ThrowAsync<OperationCanceledException>();
        _package.IsRegistered().Should().BeTrue();
        _package.IsOutdated().Should().BeTrue();

        _deployment.BeforeChange = null;
        await _package.RegisterAsync(default);

        _deployment.Packages.Should().HaveCount(developerMode ? 1 : 0);
        _classic.IsRegistered().Should().Be(!developerMode);
        _package.IsOutdated().Should().BeFalse();
    }

    /// <summary>外すときは、このフォルダのパッケージと従来の登録の両方を外し、ほかのフォルダのものは残す。</summary>
    [Fact]
    public async Task UnregisterAsync_このフォルダのものを両方外す()
    {
        _classic.Register();
        _deployment.Packages.Add(new("own", _package.Directory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));
        _deployment.Packages.Add(new("other", AppContext.BaseDirectory, IsDirectoryGone: false, new Version(1, 0, 0, 0)));

        (await _package.UnregisterAsync(default)).Should().BeTrue();

        _classic.IsRegistered().Should().BeFalse();
        _deployment.Packages.Should().ContainSingle(package => package.FullName == "other");
    }

    /// <summary>
    /// 要るファイルがすべてあり、項目を隠す印を持たない登録。印は本物のデータの置き場所にあるので、触れないようにする。
    /// </summary>
    /// <param name="directory">置き場所。</param>
    /// <param name="deployment">パッケージの登録の偽物。</param>
    /// <param name="root">従来の登録を書くレジストリ。</param>
    private sealed class VisiblePackage(string directory, IPackageDeployment deployment, RegistryKey root)
        : ContextMenuPackage(directory, deployment, root)
    {
        /// <summary>要るファイルはすべてあるとする。</summary>
        /// <returns>空の一覧。</returns>
        public override IReadOnlyList<string> FindMissingFiles() => [];

        /// <summary>隠していないとする。</summary>
        /// <returns>常に <see langword="false"/>。</returns>
        public override bool IsHidden() => false;

        /// <summary>何もしない。</summary>
        /// <param name="hidden">隠すかどうか。</param>
        public override void SetHidden(bool hidden)
        {
        }
    }

    /// <summary>
    /// マニフェストを書く。
    /// </summary>
    /// <param name="version">版。</param>
    private void WriteManifest(string version) =>
        File.WriteAllText(
            Path.Combine(_registry.Directory.FullName, "AppxManifest.xml"),
            $"<Package><Identity Name=\"StashLaunch\" Version=\"{version}\" /></Package>");

    /// <summary>
    /// レジストリを片付ける。
    /// </summary>
    public void Dispose() => _registry.Dispose();
}
