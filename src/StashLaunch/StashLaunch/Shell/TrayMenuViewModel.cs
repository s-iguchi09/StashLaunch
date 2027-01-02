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
        UpdateNowCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        UpdateLaterCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        SkipUpdateCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        NewVersion = new BindableReactiveProperty<Version?>().AddTo(ref _disposables);
        CanUpdate = new BindableReactiveProperty<bool>(true).AddTo(ref _disposables);
        HasUpdate = NewVersion.Select(version => version is not null).ToBindableReactiveProperty().AddTo(ref _disposables);
        UpdateHeader = NewVersion
            .Select(version => $"新しい版 {version} があります")
            .ToBindableReactiveProperty(string.Empty)
            .AddTo(ref _disposables);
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

    /// <summary>ウィンドウを開くコマンド。</summary>
    public ReactiveCommand<Unit> ShowCommand { get; }

    /// <summary>エクスプローラーの右クリックメニューに出すかを切り替えるコマンド。</summary>
    public ReactiveCommand<Unit> ToggleContextMenuCommand { get; }

    /// <summary>設定画面を開くコマンド。</summary>
    public ReactiveCommand<Unit> SettingsCommand { get; }

    /// <summary>アプリを終了するコマンド。</summary>
    public ReactiveCommand<Unit> ExitCommand { get; }

    /// <summary>新しい版に、今すぐ更新するコマンド。</summary>
    public ReactiveCommand<Unit> UpdateNowCommand { get; }

    /// <summary>新しい版に、次に起動したときに更新するコマンド。</summary>
    public ReactiveCommand<Unit> UpdateLaterCommand { get; }

    /// <summary>新しい版を飛ばすコマンド。</summary>
    public ReactiveCommand<Unit> SkipUpdateCommand { get; }

    /// <summary>更新のしかたを選んでもらう版。なければ <see langword="null"/>。UI スレッドで変える。</summary>
    public BindableReactiveProperty<Version?> NewVersion { get; }

    /// <summary>更新のしかたを選べるかどうか。ダウンロードしている間は選べない。</summary>
    public BindableReactiveProperty<bool> CanUpdate { get; }

    /// <summary>更新のしかたを選んでもらう版があるかどうか。</summary>
    public BindableReactiveProperty<bool> HasUpdate { get; }

    /// <summary>新しい版があることを示す、メニューの文。</summary>
    public BindableReactiveProperty<string> UpdateHeader { get; }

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
