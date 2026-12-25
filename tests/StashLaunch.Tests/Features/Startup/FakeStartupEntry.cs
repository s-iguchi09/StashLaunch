using StashLaunch.Features.Startup;

namespace StashLaunch.Tests.Features.Startup;

/// <summary>
/// メモリに持つだけの、Windows の起動時に始める登録。
/// </summary>
internal sealed class FakeStartupEntry : IStartupEntry
{
    /// <summary>登録しているコマンド。</summary>
    public string? Command { get; set; }

    /// <summary>書き込みを失敗させるかどうか。</summary>
    public bool FailsToWrite { get; set; }

    /// <inheritdoc/>
    public bool IsBlocked { get; set; }

    /// <inheritdoc/>
    public string? Read() => Command;

    /// <inheritdoc/>
    public void Write(string command) => Command = FailsToWrite ? throw new UnauthorizedAccessException() : command;

    /// <inheritdoc/>
    public void Delete() => Command = null;
}
