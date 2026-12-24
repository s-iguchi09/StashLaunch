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

    /// <summary>選んだ項目を登録するホットキーを戻したことを流す。</summary>
    private readonly Subject<HotkeyFallback> _stashFellBack = new();

    /// <summary>窓を出すホットキーを、前のキーへ戻したときに流れる。</summary>
    public Observable<HotkeyFallback> FellBack => _fellBack;

    /// <summary>選んだ項目を登録するホットキーを、窓を出すホットキーと同じなので前のキーへ戻したときに流れる。</summary>
    public Observable<HotkeyFallback> StashFellBack => _stashFellBack;

    /// <summary>
    /// 窓を出すホットキーを、前のキーへ戻したことを知らせる。
    /// </summary>
    /// <param name="failed">登録できなかったキー。</param>
    /// <param name="restored">登録し直した前のキー。</param>
    public void Report(string failed, string restored) => _fellBack.OnNext(new HotkeyFallback(failed, restored));

    /// <summary>
    /// 選んだ項目を登録するホットキーを、窓を出すホットキーと同じなので前のキーへ戻したことを知らせる。
    /// </summary>
    /// <param name="failed">使えなかったキー。</param>
    /// <param name="restored">戻したキー。使わない設定に戻したときは空。</param>
    public void ReportStash(string failed, string restored) => _stashFellBack.OnNext(new HotkeyFallback(failed, restored));

    /// <summary>
    /// 知らせる流れを閉じる。
    /// </summary>
    public void Dispose()
    {
        _fellBack.Dispose();
        _stashFellBack.Dispose();
    }
}

/// <summary>
/// 前のキーへ戻したときの中身。
/// </summary>
/// <param name="Failed">登録できなかったキー。</param>
/// <param name="Restored">登録し直した前のキー。</param>
public sealed record HotkeyFallback(string Failed, string Restored);
