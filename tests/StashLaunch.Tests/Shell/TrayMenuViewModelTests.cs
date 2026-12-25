using StashLaunch.Features.ContextMenu;
using StashLaunch.Shell;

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
}
