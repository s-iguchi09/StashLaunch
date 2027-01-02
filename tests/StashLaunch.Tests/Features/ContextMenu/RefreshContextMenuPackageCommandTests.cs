using Microsoft.Win32;
using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.ContextMenu;
using System.IO;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// <see cref="RefreshContextMenuPackageCommandHandler"/> のテスト。
/// </summary>
public sealed class RefreshContextMenuPackageCommandTests
{
    /// <summary>登録が古く、項目を出していて、パッケージの環境でないときだけ、登録し直す。</summary>
    /// <param name="outdated">登録が古いかどうか。</param>
    /// <param name="hidden">項目を隠しているかどうか。</param>
    /// <param name="packaged">パッケージの環境で動いているかどうか。</param>
    /// <param name="registerCount">登録する回数。</param>
    /// <returns>テストの完了。</returns>
    [Theory]
    [InlineData(true, false, false, 1)]
    [InlineData(false, false, false, 0)]
    [InlineData(true, true, false, 0)]
    [InlineData(true, false, true, 0)]
    public async Task HandleAsync_古いときだけ登録し直す(bool outdated, bool hidden, bool packaged, int registerCount)
    {
        var package = new FakePackage { Outdated = outdated, Hidden = hidden };
        var handler = new RefreshContextMenuPackageCommandHandler(package, NullLogger<RefreshContextMenuPackageCommandHandler>.Instance, TimeSpan.FromSeconds(30), () => packaged);

        await handler.HandleAsync(new RefreshContextMenuPackageCommand(), CancellationToken.None);

        package.RegisterCount.Should().Be(registerCount);
    }

    /// <summary>Windows の登録の処理が戻らないときは、待つのをやめる。</summary>
    /// <returns>テストの完了。</returns>
    [Fact]
    public async Task HandleAsync_登録が戻らなければ待つのをやめる()
    {
        var package = new FakePackage { Outdated = true, Hangs = true };
        var handler = new RefreshContextMenuPackageCommandHandler(package, NullLogger<RefreshContextMenuPackageCommandHandler>.Instance, TimeSpan.FromMilliseconds(100), () => false);

        var act = async () => await handler.HandleAsync(new RefreshContextMenuPackageCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<TimeoutException>();
    }

    /// <summary>存在しないフォルダだけを、なくなったとみなす。</summary>
    [Fact]
    public void IsDirectoryGone_ないときだけtrueになる()
    {
        ContextMenuPackage.IsDirectoryGone(AppContext.BaseDirectory).Should().BeFalse();
        ContextMenuPackage.IsDirectoryGone(Path.Combine(AppContext.BaseDirectory, "存在しないフォルダ", "current")).Should().BeTrue();
    }

    /// <summary>マニフェストに書かれた版を読む。</summary>
    [Fact]
    public void ReadManifestVersion_書かれた版を読む()
    {
        var version = typeof(ContextMenuPackage).Assembly.GetName().Version;
        var directory = Directory.CreateTempSubdirectory("StashLaunchTests");
        try
        {
            File.WriteAllText(
                Path.Combine(directory.FullName, "AppxManifest.xml"),
                $"<Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\"><Identity Name=\"StashLaunch\" Version=\"{version}\" /></Package>");

            new ContextMenuPackage(directory.FullName, new FakeDeployment(), Registry.CurrentUser).ReadManifestVersion().Should().Be(version);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 実際には登録しない、右クリックメニューのパッケージ。
    /// </summary>
    private sealed class FakePackage() : ContextMenuPackage(AppContext.BaseDirectory, new FakeDeployment(), Registry.CurrentUser)
    {
        /// <summary>登録が古いかどうか。</summary>
        public bool Outdated { get; init; }

        /// <summary>項目を隠しているかどうか。</summary>
        public bool Hidden { get; init; }

        /// <summary>登録の処理を戻さないかどうか。</summary>
        public bool Hangs { get; init; }

        /// <summary>登録した回数。</summary>
        public int RegisterCount { get; private set; }

        /// <summary>要るファイルはすべてあるとする。</summary>
        public override IReadOnlyList<string> FindMissingFiles() => [];

        /// <summary>隠しているかを返す。</summary>
        public override bool IsHidden() => Hidden;

        /// <summary>登録が古いかを返す。</summary>
        public override bool IsOutdated() => Outdated;

        /// <summary>項目を出せる登録はないとする。</summary>
        public override bool SettleRegistration() => false;

        /// <summary>登録した回数を数える。</summary>
        public override Task RegisterAsync(CancellationToken cancellationToken)
        {
            RegisterCount++;
            return Hangs ? Task.Delay(Timeout.Infinite, cancellationToken) : Task.CompletedTask;
        }
    }
}
