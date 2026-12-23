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
    public SettingsViewModel(IMediator mediator)
    {
        _mediator = mediator;
        var current = mediator.QueryAsync(new GetSettingsQuery()).GetAwaiter().GetResult();

        ShowHotkey = new BindableReactiveProperty<string>(current.ShowHotkey).AddTo(ref _disposables);
        HotkeyError = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);

        ShowHotkey
            .Skip(1)
            .Debounce(TypingDelay)
            .ObserveOnCurrentSynchronizationContext()
            .SubscribeAwait(async (text, ct) => await SaveHotkeyAsync(text, ct), AwaitOperation.Switch)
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
    /// 入力の後の待ち時間を待たずに、打ったホットキーを確かめて保存する。窓を閉じるときに呼ぶ。
    /// </summary>
    /// <returns>保存し終えたら完了するタスク。保存しなかったときもすぐ完了する。</returns>
    public async Task FlushAsync()
    {
        var current = await _mediator.QueryAsync(new GetSettingsQuery());
        if (ShowHotkey.Value.Trim() != current.ShowHotkey)
            await SaveHotkeyAsync(ShowHotkey.Value, CancellationToken.None);
    }

    /// <summary>
    /// 書き方が正しければホットキーを保存する。正しくなければお知らせを出し、保存しない。
    /// </summary>
    /// <param name="text">ホットキー。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask SaveHotkeyAsync(string text, CancellationToken cancellationToken)
    {
        if (!HotkeyGesture.TryParse(text, out _))
        {
            HotkeyError.Value = "「Ctrl+Alt+S」のように、修飾キーとキーを + でつないで書いてください。";
            return;
        }

        HotkeyError.Value = string.Empty;
        await SaveAsync(settings => settings with { ShowHotkey = text.Trim() }, cancellationToken);
    }

    /// <summary>
    /// 今の設定の一部を変えて保存する。
    /// </summary>
    /// <param name="change">設定の変え方。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask SaveAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken)
    {
        var current = await _mediator.QueryAsync(new GetSettingsQuery(), cancellationToken);
        var saved = await _mediator.SendAsync(new SaveSettingsCommand(change(current)), cancellationToken);
        Message.Value = saved ? string.Empty : "設定を保存できませんでした。settings.json に書き込めるかを確かめてください。";
    }
}
