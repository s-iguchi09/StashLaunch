using StashLaunch.Shared.Interop;

namespace StashLaunch.Tests.Shared.Interop;

/// <summary>
/// <see cref="ExplorerSelection"/> のテスト。エクスプローラーのウィンドウでの動きは、実機で確かめる。
/// </summary>
public sealed class ExplorerSelectionTests
{
    /// <summary>前面のウィンドウがないときは、エクスプローラーに尋ねずに空を返す。</summary>
    [Fact]
    public void GetPaths_ウィンドウがなければ空()
    {
        ExplorerSelection.GetPaths(0).Should().BeEmpty();
    }
}
