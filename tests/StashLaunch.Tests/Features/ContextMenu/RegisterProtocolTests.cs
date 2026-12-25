using StashLaunch.ShellExtension;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューから本体へパスを送る形式のテスト。
/// </summary>
public class RegisterProtocolTests
{
    /// <summary>送る形にしたものを読むと、元のパスと登録先のタブに戻る。</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(12L)]
    public void Encode_読むと元の要求に戻る(long? tabId)
    {
        string[] paths = [@"C:\作業\a.txt", @"\\server\share\フォルダ"];

        var message = RegisterProtocol.Encode(new(tabId, paths));

        RegisterProtocol.TryReadLength(message.AsSpan(0, RegisterProtocol.HeaderSize), out var length).Should().BeTrue();
        length.Should().Be(message.Length - RegisterProtocol.HeaderSize);
        var request = RegisterProtocol.DecodeBody(message.AsSpan(RegisterProtocol.HeaderSize));
        request.TabId.Should().Be(tabId);
        request.Paths.Should().Equal(paths);
    }

    /// <summary>負の長さや、上限を超える長さは受け付けない。</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(RegisterProtocol.MaxBodySize + 1)]
    public void TryReadLength_範囲外の長さは受け付けない(int length)
    {
        var header = BitConverter.GetBytes(length);

        RegisterProtocol.TryReadLength(header, out _).Should().BeFalse();
    }
}
