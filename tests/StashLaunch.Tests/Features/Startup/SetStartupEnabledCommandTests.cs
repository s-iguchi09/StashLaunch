using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.Startup;

namespace StashLaunch.Tests.Features.Startup;

/// <summary>
/// Windows の起動時に始める登録のテスト。
/// </summary>
public class SetStartupEnabledCommandTests
{
    /// <summary>登録。</summary>
    private readonly FakeStartupEntry _entry = new();

    /// <summary>オンにすると、ウィンドウを開かずに始めるコマンドを登録し、オフにすると消す。</summary>
    [Fact]
    public async Task Handle_登録して消す()
    {
        (await SetAsync(true)).Succeeded.Should().BeTrue();
        _entry.Command.Should().Be($"\"{Environment.ProcessPath}\" --background");
        (await GetStateAsync()).Should().Be(StartupState.Enabled);

        (await SetAsync(false)).Succeeded.Should().BeTrue();
        _entry.Command.Should().BeNull();
        (await GetStateAsync()).Should().Be(StartupState.Disabled);
    }

    /// <summary>Windows の設定でオフになっていれば、できたことにせず、理由を返す。</summary>
    [Fact]
    public async Task Handle_Windowsの設定でオフなら知らせる()
    {
        _entry.IsBlocked = true;

        var result = await SetAsync(true);

        result.Should().Be(new StartupChangeResult(false, SetStartupEnabledCommandHandler.BlockedMessage));
        (await GetStateAsync()).Should().Be(StartupState.Blocked);
    }

    /// <summary>パッケージの環境では、Windows から見えない場所に書き込まれるので、登録しない。</summary>
    [Fact]
    public async Task Handle_パッケージの環境では登録しない()
    {
        (await SetAsync(true, isPackaged: true)).Succeeded.Should().BeFalse();

        _entry.Command.Should().BeNull();
    }

    /// <summary>書き込めなければ、例外にせず理由を返す。</summary>
    [Fact]
    public async Task Handle_書き込めなければ理由を返す()
    {
        _entry.FailsToWrite = true;

        var result = await SetAsync(true);

        result.Succeeded.Should().BeFalse();
        result.Reason.Should().NotBeEmpty();
    }

    /// <summary>別のフォルダの本体を指す登録は、登録していないものとして扱う。</summary>
    [Fact]
    public async Task GetState_別の本体の登録は数えない()
    {
        _entry.Command = @"""C:\Other\StashLaunch.exe"" --background";

        (await GetStateAsync()).Should().Be(StartupState.Disabled);
    }

    /// <summary>
    /// 登録を変える。
    /// </summary>
    /// <param name="enabled">始めるかどうか。</param>
    /// <param name="isPackaged">パッケージの環境で動いていることにするかどうか。</param>
    /// <returns>結果。</returns>
    private ValueTask<StartupChangeResult> SetAsync(bool enabled, bool isPackaged = false) =>
        new SetStartupEnabledCommandHandler(_entry, NullLogger<SetStartupEnabledCommandHandler>.Instance, () => isPackaged)
            .HandleAsync(new(enabled), default);

    /// <summary>
    /// 登録の状態を調べる。
    /// </summary>
    /// <returns>状態。</returns>
    private ValueTask<StartupState> GetStateAsync() =>
        new GetStartupStateQueryHandler(_entry, NullLogger<GetStartupStateQueryHandler>.Instance).HandleAsync(new(), default);
}
