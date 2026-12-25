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

    /// <summary>前の版の登録が残っているときに失敗したら、二重に出ないよう従来の登録は外し、失敗を知らせる。</summary>
    [Fact]
    public async Task RegisterAsync_前の版が残っていれば失敗を知らせる()
    {
        _deployment.DeveloperMode = true;
        _deployment.Packages.Add(new("old", _package.Directory, IsDirectoryGone: false, new Version(0, 9, 0, 0)));
        _deployment.BeforeChange = () => throw new InvalidOperationException("失敗");

        await FluentActions.Awaiting(() => _package.RegisterAsync(default)).Should().ThrowAsync<InvalidOperationException>();

        _classic.IsRegistered().Should().BeFalse();
        _package.IsRegistered().Should().BeTrue();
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
