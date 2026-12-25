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

    /// <summary>消すのを失敗させるかどうか。</summary>
    public bool FailsToDelete { get; set; }

    /// <summary>Windows の設定でオフになっていることにするかどうか。</summary>
    public bool IsBlocked { get; set; }

    /// <summary>
    /// 登録しているコマンドを返す。
    /// </summary>
    /// <returns>コマンド。</returns>
    public string? Read() => Command;

    /// <summary>
    /// コマンドを覚える。<see cref="FailsToWrite"/> なら例外を投げる。
    /// </summary>
    /// <param name="command">コマンド。</param>
    public void Write(string command) => Command = FailsToWrite ? throw new UnauthorizedAccessException() : command;

    /// <summary>
    /// コマンドを忘れる。<see cref="FailsToDelete"/> なら例外を投げる。
    /// </summary>
    public void Delete() => Command = FailsToDelete ? throw new UnauthorizedAccessException() : null;
}
