using StashLaunch.Features.EasyRegister;

namespace StashLaunch.Tests.Features.EasyRegister;

/// <summary>
/// 決めた一覧を返す <see cref="IClipboardReader"/>。
/// </summary>
/// <param name="targets">初めに返す一覧。</param>
public sealed class FakeClipboard(IReadOnlyList<string> targets) : IClipboardReader
{
    /// <summary>返す一覧。</summary>
    public IReadOnlyList<string> Targets { get; set; } = targets;

    /// <summary>返すのを待たせる処理。</summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>読まれた回数。</summary>
    public int ReadCount { get; private set; }

    /// <summary>
    /// 呼ばれたときの一覧を返す。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>一覧。</returns>
    public async Task<IReadOnlyList<string>> ReadTargetsAsync(CancellationToken cancellationToken)
    {
        ReadCount++;
        var targets = Targets;
        await Gate;
        return targets;
    }
}
