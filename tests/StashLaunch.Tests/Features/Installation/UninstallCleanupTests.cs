using Microsoft.Win32;
using StashLaunch.Tests.Features.ContextMenu;
using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Features.Installation;
using StashLaunch.Features.Startup;
using StashLaunch.Tests.Features.Startup;

namespace StashLaunch.Tests.Features.Installation;

/// <summary>
/// <see cref="UninstallCleanup"/> のテスト。
/// </summary>
public sealed class UninstallCleanupTests
{
    /// <summary>この本体の自動起動の登録を消し、右クリックメニューの登録と隠す印を消す。</summary>
    [Fact]
    public void Run_登録と印を消す()
    {
        var startup = new FakeStartupEntry { Command = SetStartupEnabledCommandHandler.CommandLine };
        var package = new FakePackage();

        Run(package, startup);

        startup.Command.Should().BeNull();
        package.UnregisterCount.Should().Be(1);
        package.Hidden.Should().BeFalse();
    }

    /// <summary>別のフォルダの本体の自動起動の登録と、隠す印は残す。</summary>
    [Fact]
    public void Run_別のフォルダの本体のものは残す()
    {
        var startup = new FakeStartupEntry { Command = "\"C:\\other\\StashLaunch.exe\" --background" };
        var package = new FakePackage { OthersRemain = true };

        Run(package, startup);

        startup.Command.Should().NotBeNull();
        package.Hidden.Should().BeTrue();
    }

    /// <summary>右クリックメニューの登録を外せなくても、例外を出さず、自動起動の登録は消す。</summary>
    [Fact]
    public void Run_1つに失敗しても残りを続ける()
    {
        var startup = new FakeStartupEntry { Command = SetStartupEnabledCommandHandler.CommandLine };

        Run(new FakePackage { Fails = true }, startup);

        startup.Command.Should().BeNull();
    }

    /// <summary>自動起動の登録を消せなくても、例外を出さず、右クリックメニューの登録と隠す印は消す。</summary>
    [Fact]
    public void Run_自動起動の登録を消せなくても残りを続ける()
    {
        var startup = new FakeStartupEntry { Command = SetStartupEnabledCommandHandler.CommandLine, FailsToDelete = true };
        var package = new FakePackage();

        Run(package, startup);

        package.UnregisterCount.Should().Be(1);
        package.Hidden.Should().BeFalse();
    }

    /// <summary>
    /// 後始末をする。
    /// </summary>
    /// <param name="package">右クリックメニューのパッケージ。</param>
    /// <param name="startup">Windows の起動時に始める登録。</param>
    private static void Run(ContextMenuPackage package, IStartupEntry startup) =>
        new UninstallCleanup(package, startup, NullLogger<UninstallCleanup>.Instance).Run();

    /// <summary>
    /// 実際には登録を変えない、右クリックメニューのパッケージ。
    /// </summary>
    private sealed class FakePackage() : ContextMenuPackage(AppContext.BaseDirectory, new FakeDeployment(), Registry.CurrentUser)
    {
        /// <summary>別のフォルダの登録が残ることにするかどうか。</summary>
        public bool OthersRemain { get; init; }

        /// <summary>登録を外すのを失敗させるかどうか。</summary>
        public bool Fails { get; init; }

        /// <summary>項目を隠しているかどうか。</summary>
        public bool Hidden { get; private set; } = true;

        /// <summary>登録を外した回数。</summary>
        public int UnregisterCount { get; private set; }

        /// <summary>隠すかどうかを決める。</summary>
        public override void SetHidden(bool hidden) => Hidden = hidden;

        /// <summary>外した回数を数える。</summary>
        public override Task<bool> UnregisterAsync(CancellationToken cancellationToken)
        {
            UnregisterCount++;
            return Fails ? throw new InvalidOperationException() : Task.FromResult(OthersRemain);
        }
    }
}
