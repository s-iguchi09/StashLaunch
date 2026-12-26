using StashLaunch.Shared.Interop;
using System.Runtime.InteropServices;

namespace StashLaunch.Tests.Shared.Interop;

/// <summary>
/// Windows に渡す構造体の大きさのテスト。違っていても例外にならず、呼び出しが静かに失敗するだけなので、ここで確かめる。
/// </summary>
public class StructLayoutTests
{
    /// <summary>64 ビットの Windows の定義と同じ大きさになる。</summary>
    [Fact]
    public void 大きさがWindowsの定義と同じ()
    {
        Marshal.SizeOf<RawInputDevice>().Should().Be(16);
        Marshal.SizeOf<RawInputHeader>().Should().Be(24);
        Marshal.SizeOf<RawInput>().Should().Be(48);
        Marshal.SizeOf<MonitorInfo>().Should().Be(40);
        Marshal.SizeOf<NotifyIconData>().Should().Be(976);
    }
}
