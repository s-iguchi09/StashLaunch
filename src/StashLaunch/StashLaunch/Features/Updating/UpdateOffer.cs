using R3;

namespace StashLaunch.Features.Updating;

/// <summary>
/// 利用者に更新のしかたを選んでもらう、新しい版。
/// </summary>
public sealed class UpdateOffer : IDisposable
{
    /// <summary>選んでもらう版。無ければ <see langword="null"/>。どのスレッドからも変わる。</summary>
    public ReactiveProperty<AvailableUpdate?> Current { get; } = new();

    /// <summary>
    /// 知らせる流れを閉じる。
    /// </summary>
    public void Dispose() => Current.Dispose();
}
