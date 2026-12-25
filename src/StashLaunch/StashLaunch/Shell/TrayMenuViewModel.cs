using R3;
using StashLaunch.Features.ContextMenu;

namespace StashLaunch.Shell;

/// <summary>
/// トレイのメニューの ViewModel。選ばれたことを知らせるだけで、処理は <see cref="ShellController"/> が行う。
/// </summary>
public sealed class TrayMenuViewModel : IDisposable
{
    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>
    /// 右クリックメニューの状態がまだわからないものとして初期化する。
    /// </summary>
    public TrayMenuViewModel()
    {
        ShowCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        ToggleContextMenuCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        SettingsCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        ExitCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        ContextMenuState = new BindableReactiveProperty<ContextMenuState>(Features.ContextMenu.ContextMenuState.Unavailable).AddTo(ref _disposables);
        IsInContextMenu = ContextMenuState
            .Select(IsEnabledState)
            .ToBindableReactiveProperty()
            .AddTo(ref _disposables);
        CanToggleContextMenu = ContextMenuState
            .Select(state => state != Features.ContextMenu.ContextMenuState.Unavailable)
            .ToBindableReactiveProperty()
            .AddTo(ref _disposables);

        // 印を変えられたら切り替えを頼み、印は実際の状態に戻しておく。切り替わったら、状態に合わせて変わる
        IsInContextMenu
            .Where(value => value != IsEnabledState(ContextMenuState.Value))
            .Subscribe(_ =>
            {
                IsInContextMenu.Value = IsEnabledState(ContextMenuState.Value);
                ToggleContextMenuCommand.Execute(Unit.Default);
            })
            .AddTo(ref _disposables);
    }

    /// <summary>窓を出すコマンド。</summary>
    public ReactiveCommand<Unit> ShowCommand { get; }

    /// <summary>エクスプローラーの右クリックメニューに出すかを切り替えるコマンド。</summary>
    public ReactiveCommand<Unit> ToggleContextMenuCommand { get; }

    /// <summary>設定の窓を開くコマンド。</summary>
    public ReactiveCommand<Unit> SettingsCommand { get; }

    /// <summary>アプリを終了するコマンド。</summary>
    public ReactiveCommand<Unit> ExitCommand { get; }

    /// <summary>エクスプローラーの右クリックメニューの状態。UI スレッドで変える。</summary>
    public BindableReactiveProperty<ContextMenuState> ContextMenuState { get; }

    /// <summary>エクスプローラーの右クリックメニューに出しているかどうか。メニューから変えると、切り替えを頼む。</summary>
    public BindableReactiveProperty<bool> IsInContextMenu { get; }

    /// <summary>エクスプローラーの右クリックメニューに出すかを切り替えられるかどうか。</summary>
    public BindableReactiveProperty<bool> CanToggleContextMenu { get; }

    /// <summary>
    /// エクスプローラーの右クリックメニューに出している状態かを調べる。
    /// </summary>
    /// <param name="state">状態。</param>
    /// <returns>出していれば <see langword="true"/>。</returns>
    private static bool IsEnabledState(ContextMenuState state) => state == Features.ContextMenu.ContextMenuState.Enabled;

    /// <summary>
    /// コマンドとプロパティを破棄する。
    /// </summary>
    public void Dispose() => _disposables.Dispose();
}
