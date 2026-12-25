using R3;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shell;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Shell;

/// <summary>
/// <see cref="MainWindowViewModel"/> のテスト。
/// </summary>
public class MainWindowViewModelTests
{
    /// <summary>隠すコマンドが要求として送られる。</summary>
    [Fact]
    public void HideCommand_隠す要求を送る()
    {
        var mediator = new RecordingMediator();
        using var viewModel = new MainWindowViewModel(mediator);

        ((System.Windows.Input.ICommand)viewModel.HideCommand).Execute(null);

        mediator.Requests.Should().ContainSingle().Which.Should().BeOfType<HideLauncherCommand>();
    }

    /// <summary>入力の途中だった内容を消す。</summary>
    [Fact]
    public void Reset_検索欄を空にする()
    {
        using var viewModel = new MainWindowViewModel(new RecordingMediator());
        viewModel.SearchText.Value = "途中";

        viewModel.Reset();

        viewModel.SearchText.Value.Should().BeEmpty();
    }

    /// <summary>検索の文字を打つと、展開したフォルダの中身を閉じる。</summary>
    [Fact]
    public async Task SearchText_文字を打つと展開した中身を閉じる()
    {
        using var context = new StashTestContext();
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        using var viewModel = new MainWindowViewModel(context.Mediator);
        await Task.Yield();
        var folder = context.CreateFolder("Docs");
        await context.Mediator.SendAsync(new StashItemsCommand(1, [folder], 0));
        await viewModel.Board.LoadAsync();
        viewModel.Board.SelectedIndex.Value = 0;
        viewModel.Board.ExpandSelectedCommand.Execute(Unit.Default);
        var tile = viewModel.Board.Tiles[0];
        var expanded = tile.IsExpanded.Value;

        viewModel.SearchText.Value = "d";

        expanded.Should().BeTrue();
        tile.IsExpanded.Value.Should().BeFalse();
        tile.Expansion.Value.Should().BeNull();
    }

    /// <summary>キーで📌のロックを切り替えられる。自動で隠さない設定のときは使えない。</summary>
    [Fact]
    public void TogglePinCommand_ロックを切り替える()
    {
        using var viewModel = new MainWindowViewModel(new RecordingMediator());

        viewModel.TogglePinCommand.Execute(Unit.Default);
        var pinned = viewModel.IsPinned.Value;
        viewModel.TogglePinCommand.Execute(Unit.Default);
        viewModel.AutoHide.Value = false;

        pinned.Should().BeTrue();
        viewModel.IsPinned.Value.Should().BeFalse();
        viewModel.TogglePinCommand.CanExecute().Should().BeFalse();
    }

    /// <summary>📌のロック中と、自動で隠さない設定のときは、フォーカスが外れても隠さない。隠すとロックは外れる。</summary>
    [Fact]
    public void HidesOnDeactivate_ロックと設定に従う()
    {
        using var viewModel = new MainWindowViewModel(new RecordingMediator());
        var initial = viewModel.HidesOnDeactivate;
        viewModel.IsPinned.Value = true;
        var pinned = viewModel.HidesOnDeactivate;
        viewModel.Reset();
        var reset = viewModel.HidesOnDeactivate;
        viewModel.AutoHide.Value = false;

        initial.Should().BeTrue();
        pinned.Should().BeFalse();
        reset.Should().BeTrue();
        viewModel.HidesOnDeactivate.Should().BeFalse();
    }

    /// <summary>
    /// 送られた要求を記録するだけの <see cref="IMediator"/>。
    /// </summary>
    private sealed class RecordingMediator : IMediator
    {
        /// <summary>送られた要求。</summary>
        public List<object> Requests { get; } = [];

        /// <summary>
        /// 変更の要求を記録し、既定値を返す。
        /// </summary>
        public ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            Requests.Add(command);
            return ValueTask.FromResult(default(TResult)!);
        }

        /// <summary>
        /// 読み取りの要求を記録し、既定値を返す。
        /// </summary>
        public ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
        {
            Requests.Add(query);
            return ValueTask.FromResult(default(TResult)!);
        }
    }
}
