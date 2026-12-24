using R3;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shell;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定の窓の ViewModel。変えた値はすぐに保存し、設定を使う画面へ反映する。
/// </summary>
public sealed class SettingsViewModel : IDisposable
{
    /// <summary>値を書き終えたとみなすまで待つ長さ。打っている途中の文字で保存しないため。</summary>
    private static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(600);

    /// <summary>要求の送り先。</summary>
    private readonly IMediator _mediator;

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 今の設定を読んで初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="hotkeyFallback">入れたホットキーを登録できず、前のキーへ戻したことの知らせ。</param>
    public SettingsViewModel(IMediator mediator, HotkeyFallbackNotifier hotkeyFallback)
    {
        _mediator = mediator;
        var current = mediator.QueryAsync(new GetSettingsQuery()).GetAwaiter().GetResult();

        ShowHotkey = new BindableReactiveProperty<string>(current.ShowHotkey).AddTo(ref _disposables);
        HotkeyError = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);

        ShowHotkey
            .Skip(1)
            .Where(_ => !_showingFallback)
            .Do(_ => _inputVersion++)
            .Select(text => (Text: text, Version: _inputVersion))
            .Debounce(TypingDelay)
            .ObserveOnCurrentSynchronizationContext()
            .SubscribeAwait(async (input, ct) => await SaveHotkeyAsync(input.Text, input.Version, ct), AwaitOperation.Switch)
            .AddTo(ref _disposables);

        hotkeyFallback.FellBack
            .ObserveOnCurrentSynchronizationContext()
            .Subscribe(ShowFallback)
            .AddTo(ref _disposables);
    }

    /// <summary>窓を出すホットキー。「Ctrl+Alt+S」のように書く。</summary>
    public BindableReactiveProperty<string> ShowHotkey { get; }

    /// <summary>ホットキーの書き方が正しくないときのお知らせ。正しければ空。</summary>
    public BindableReactiveProperty<string> HotkeyError { get; }

    /// <summary>保存できなかったときなどのお知らせ。無ければ空。</summary>
    public BindableReactiveProperty<string> Message { get; }

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();

    /// <summary>
    /// ホットキーの入力欄を書き換えた回数。同じ文字に打ち直したときも、新しい入力として数える。
    /// </summary>
    private int _inputVersion;

    /// <summary>
    /// 最後に保存を試みたときの <see cref="_inputVersion"/>。登録できずに前のキーへ戻されたキーを、窓を閉じるときに保存し直さないために使う。
    /// </summary>
    private int _handledVersion;

    /// <summary>
    /// 最後に保存を試みたホットキー。前のキーへ戻した知らせが、それより後に入れたキーのものでないかを確かめるのに使う。
    /// </summary>
    private string _handledText = string.Empty;

    /// <summary>
    /// 前のキーへ戻したことを入力欄に出している途中かどうか。この間に書き換えた入力欄は、利用者の入力として扱わず、保存しない。
    /// </summary>
    private bool _showingFallback;

    /// <summary>
    /// 入れたホットキーを登録できず、前のキーへ戻したことを知らせ、入力欄を登録しているキーに戻す。
    /// 戻した後に利用者が打ち直していれば、その入力を消さないよう、入力欄はそのままにする。
    /// 知らせが届く前に、ほかのキーの保存を試みていたら、そのキーを上書きしないよう、何もしない。
    /// </summary>
    /// <param name="fallback">登録できなかったキーと、登録し直した前のキー。</param>
    private void ShowFallback(HotkeyFallback fallback)
    {
        if (fallback.Failed != _handledText)
            return;

        HotkeyError.Value = $"{fallback.Failed} はほかのアプリが使っているようです。{fallback.Restored} のままにしました。";
        if (_handledVersion != _inputVersion)
            return;

        _showingFallback = true;
        try
        {
            ShowHotkey.Value = fallback.Restored;
        }
        finally
        {
            _showingFallback = false;
        }
    }

    /// <summary>
    /// 入力の後の待ち時間を待たずに、まだ保存を試みていないホットキーを確かめて保存する。窓を閉じるときに呼ぶ。
    /// </summary>
    /// <returns>保存できたか、保存するものが無ければ <see langword="true"/>。保存できなかったら <see langword="false"/>。</returns>
    public async Task<bool> FlushAsync()
    {
        if (_handledVersion == _inputVersion)
            return true;

        return await SaveHotkeyAsync(ShowHotkey.Value, _inputVersion, CancellationToken.None);
    }

    /// <summary>
    /// 書き方が正しければホットキーを保存する。正しくなければお知らせを出し、保存しない。
    /// </summary>
    /// <param name="text">ホットキー。</param>
    /// <param name="version">この入力をしたときの、入力欄を書き換えた回数。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>保存できたか、書き方が正しくなくて保存しなかったら <see langword="true"/>。保存できなかったら <see langword="false"/>。</returns>
    private async ValueTask<bool> SaveHotkeyAsync(string text, int version, CancellationToken cancellationToken)
    {
        var hotkey = text.Trim();
        _handledVersion = version;
        _handledText = hotkey;
        if (!HotkeyGesture.TryParse(text, out _))
        {
            HotkeyError.Value = "「Ctrl+Alt+S」のように、修飾キーとキーを + でつないで書いてください。";
            return true;
        }

        HotkeyError.Value = string.Empty;
        return await SaveAsync(settings => settings with { ShowHotkey = hotkey }, cancellationToken);
    }

    /// <summary>
    /// 今の設定の一部を変えて保存する。
    /// </summary>
    /// <param name="change">設定の変え方。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>保存できたら <see langword="true"/>。</returns>
    private async ValueTask<bool> SaveAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken)
    {
        var saved = await _mediator.SendAsync(new SaveSettingsCommand(change), cancellationToken);
        Message.Value = saved ? string.Empty : SaveFailedMessage;
        return saved;
    }

    /// <summary>保存できなかったときのお知らせ。</summary>
    public const string SaveFailedMessage = "設定を保存できませんでした。settings.json に書き込めるかを確かめてください。";
}
