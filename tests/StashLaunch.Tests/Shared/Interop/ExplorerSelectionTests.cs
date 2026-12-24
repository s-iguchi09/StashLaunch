using StashLaunch.Shared.Interop;

namespace StashLaunch.Tests.Shared.Interop;

/// <summary>
/// <see cref="ExplorerSelection"/> のテスト。エクスプローラーの窓での動きは、実機で確かめる。
/// </summary>
public sealed class ExplorerSelectionTests
{
    /// <summary>前面の窓が無いときは、エクスプローラーに尋ねずに空を返す。</summary>
    [Fact]
    public void GetPaths_窓が無ければ空()
    {
        ExplorerSelection.GetPaths(0).Should().BeEmpty();
    }
}
