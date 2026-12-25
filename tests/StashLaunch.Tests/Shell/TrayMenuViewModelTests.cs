using R3;
using StashLaunch.Features.ContextMenu;
using StashLaunch.Shared;
using StashLaunch.Shell;
using System.Reflection;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using TestedMenuItem = System.Windows.Controls.MenuItem;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="TrayMenuViewModel"/> のテスト。
/// </summary>
public sealed class TrayMenuViewModelTests
{
    /// <summary>右クリックメニューの状態に合わせて、印と、選べるかどうかが変わる。</summary>
    /// <param name="state">右クリックメニューの状態。</param>
    /// <param name="isChecked">印が付くかどうか。</param>
    /// <param name="canToggle">選べるかどうか。</param>
    [Theory]
    [InlineData(ContextMenuState.Unavailable, false, false)]
    [InlineData(ContextMenuState.Disabled, false, true)]
    [InlineData(ContextMenuState.Enabled, true, true)]
    public void ContextMenuState_印と選べるかに反映する(ContextMenuState state, bool isChecked, bool canToggle)
    {
        using var viewModel = new TrayMenuViewModel();

        viewModel.ContextMenuState.Value = state;

        viewModel.IsInContextMenu.Value.Should().Be(isChecked);
        viewModel.CanToggleContextMenu.Value.Should().Be(canToggle);
    }

    /// <summary>選んでもらう版があるときだけ、更新の項目を出す。</summary>
    [Fact]
    public void NewVersion_あるときだけ項目を出す()
    {
        using var viewModel = new TrayMenuViewModel();
        viewModel.HasUpdate.Value.Should().BeFalse();

        viewModel.NewVersion.Value = new Version(1, 3, 0);

        viewModel.HasUpdate.Value.Should().BeTrue();
        viewModel.UpdateHeader.Value.Should().Be("新しい版 1.3.0 があります");

        viewModel.NewVersion.Value = null;
        viewModel.HasUpdate.Value.Should().BeFalse();
    }

    /// <summary>アプリの側が状態を変えただけでは、切り替えを頼まない。</summary>
    [Fact]
    public void ContextMenuState_変えても切り替えを頼まない()
    {
        using var viewModel = new TrayMenuViewModel();
        var count = 0;
        using var subscription = viewModel.ToggleContextMenuCommand.Subscribe(_ => count++);

        viewModel.ContextMenuState.Value = ContextMenuState.Enabled;
        viewModel.ContextMenuState.Value = ContextMenuState.Disabled;

        count.Should().Be(0);
    }

    /// <summary>クリックでも、支援技術の切り替えでも、1 回だけ切り替えを頼み、印は状態が変わるまでそのままにする。</summary>
    /// <param name="usesToggle">支援技術の切り替えで操作するかどうか。</param>
    /// <returns>テストの完了。</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TrayMenu_操作すると1回だけ切り替えを頼む(bool usesToggle)
    {
        using var worker = new StaWorker("TrayMenuTests");

        var result = await worker.RunAsync(() =>
        {
            using var viewModel = new TrayMenuViewModel();
            viewModel.ContextMenuState.Value = ContextMenuState.Enabled;
            var count = 0;
            using var subscription = viewModel.ToggleContextMenuCommand.Subscribe(_ => count++);
            var menu = new TrayMenu { DataContext = viewModel };
            var item = menu.Items.OfType<TestedMenuItem>().Single(candidate => candidate.IsCheckable);

            // バインドは後から行われるので、済むまで待つ
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            var before = item.IsChecked;

            if (usesToggle)
                ((IToggleProvider)new MenuItemAutomationPeer(item)).Toggle();
            else
                typeof(TestedMenuItem).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic, [])!.Invoke(item, null);
            return (Before: before, After: item.IsChecked, Count: count);
        });

        result.Should().Be((true, true, 1));
    }
}
