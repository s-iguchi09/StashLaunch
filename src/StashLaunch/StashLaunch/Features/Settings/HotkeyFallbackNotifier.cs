using R3;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓で入れたホットキーを登録できず、前のキーへ戻したことを、開いている設定の窓へ知らせる。
/// 設定の窓は開いたときにしか設定を読まないので、戻したキーを入力欄に出すために使う。
/// </summary>
public sealed class HotkeyFallbackNotifier : IDisposable
{
    /// <summary>戻したことを流す。</summary>
    private readonly Subject<HotkeyFallback> _fellBack = new();

    /// <summary>前のキーへ戻したときに流れる。</summary>
    public Observable<HotkeyFallback> FellBack => _fellBack;

    /// <summary>
    /// 前のキーへ戻したことを知らせる。
    /// </summary>
    /// <param name="failed">登録できなかったキー。</param>
    /// <param name="restored">登録し直した前のキー。</param>
    public void Report(string failed, string restored) => _fellBack.OnNext(new HotkeyFallback(failed, restored));

    /// <summary>
    /// 知らせる流れを閉じる。
    /// </summary>
    public void Dispose() => _fellBack.Dispose();
}

/// <summary>
/// 前のキーへ戻したときの中身。
/// </summary>
/// <param name="Failed">登録できなかったキー。</param>
/// <param name="Restored">登録し直した前のキー。</param>
public sealed record HotkeyFallback(string Failed, string Restored);
