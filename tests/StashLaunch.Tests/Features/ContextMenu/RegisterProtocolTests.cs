using StashLaunch.ShellExtension;

namespace StashLaunch.Tests.Features.ContextMenu;

/// <summary>
/// 右クリックメニューから本体へパスを送る形式のテスト。
/// </summary>
public class RegisterProtocolTests
{
    /// <summary>右クリックメニューの DLL は本体と別に更新されることがあるので、バイト列の形を変えない。</summary>
    [Fact]
    public void Encode_形を変えない() =>
        RegisterProtocol.Encode(new(3, ["C:\\あ"])).Should().Equal([13, 0, 0, 0, .. "?tab=3\nC:\\あ"u8]);

    /// <summary>上限を超える要求は、受け手が捨てない大きさに分け、順番もタブも保つ。</summary>
    [Fact]
    public void EncodeAll_上限を超えたら分ける()
    {
        var paths = Enumerable.Range(0, 400).Select(i => $@"C:\{i}\" + new string('あ', 10_000)).ToList();

        var decoded = RegisterProtocol.EncodeAll(new(long.MaxValue, paths)).Select(message =>
        {
            RegisterProtocol.TryReadLength(message, out var length).Should().BeTrue();
            length.Should().Be(message.Length - RegisterProtocol.HeaderSize);
            return RegisterProtocol.DecodeBody(message.AsSpan(RegisterProtocol.HeaderSize));
        }).ToList();

        decoded.Should().HaveCount(3).And.OnlyContain(request => request.TabId == long.MaxValue);
        decoded.SelectMany(request => request.Paths).Should().Equal(paths);
    }

    /// <summary>普通の大きさなら 1 つのままで、パスが無ければ何も送らない。</summary>
    [Fact]
    public void EncodeAll_小さければ分けない()
    {
        var request = new RegisterRequest(null, [@"C:\a.txt", @"C:\b.txt"]);

        RegisterProtocol.EncodeAll(request).Should().ContainSingle().Which.Should().Equal(RegisterProtocol.Encode(request));
        RegisterProtocol.EncodeAll(new(1, [])).Should().BeEmpty();
    }

    /// <summary>長さの上限ちょうどまで受け付ける。</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(RegisterProtocol.MaxBodySize, true)]
    [InlineData(RegisterProtocol.MaxBodySize + 1, false)]
    public void TryReadLength_長さの境目(int length, bool expected) =>
        RegisterProtocol.TryReadLength(BitConverter.GetBytes(length), out _).Should().Be(expected);

    /// <summary>壊れた本文でも例外を出さず、数字でないタブの行はパスとして扱う。</summary>
    [Fact]
    public void DecodeBody_壊れた本文でも落ちない()
    {
        RegisterProtocol.DecodeBody([]).Paths.Should().BeEmpty();
        RegisterProtocol.DecodeBody([0xFF, 0xFE, 0x0A, 0x80]).TabId.Should().BeNull();
        RegisterProtocol.DecodeBody("?tab=-1\nC:\\a"u8).TabId.Should().BeNull();
        RegisterProtocol.DecodeBody("?tab=99999999999999999999\nC:\\a"u8).TabId.Should().BeNull();
    }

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
