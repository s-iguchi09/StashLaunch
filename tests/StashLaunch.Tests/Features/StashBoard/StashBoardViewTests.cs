using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.StashBoard;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="StashBoardView"/> の XAML が読み込めることのテスト。リソースやテンプレートの誤りは、読み込んで初めて分かるため。
/// </summary>
public class StashBoardViewTests
{
    /// <summary>
    /// タブ、カテゴリの見出し、名前の入力欄を含めて、ビューを組み立てられる。
    /// 利用者の画面に何も出さないよう、ウィンドウは開かずに配置だけを行う(展開した中身はポップアップのウィンドウが開くので試さない)。
    /// </summary>
    [Fact]
    public async Task ビューを組み立てられる()
    {
        using var context = new StashTestContext();
        var folder = context.CreateFolder("Docs");
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "a.txt"), string.Empty);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var frame = new DispatcherFrame();
                _ = RunAsync(context, folder).ContinueWith(task =>
                {
                    failure = task.Exception?.GetBaseException();
                    frame.Continue = false;
                }, TaskScheduler.FromCurrentSynchronizationContext());
                Dispatcher.PushFrame(frame);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var finished = await Task.Run(() => thread.Join(TimeSpan.FromSeconds(30)));

        finished.Should().BeTrue("ビューの組み立てが30秒以内に終わる");
        failure.Should().BeNull();
    }

    /// <summary>
    /// ビューを作り、項目を登録し、「カテゴリ」タブも開いて組み立てる。UI のスレッドで動く。
    /// </summary>
    /// <param name="context">テストの環境。</param>
    /// <param name="folder">登録するフォルダ。</param>
    /// <returns>処理の完了。</returns>
    private static async Task RunAsync(StashTestContext context, string folder)
    {
        using var board = new StashBoardViewModel(context.Mediator, Observable.Return(true), NullLogger<StashBoardViewModel>.Instance);
        var view = new StashBoardView { DataContext = board };
        board.DropCommand.Execute(new StashDrop(0, [folder, "https://example.com/"], null));
        await WaitUntilAsync(() => board.Tiles.Count(t => !t.IsEmpty) == 2);
        board.ApplyKeyboard(KeyboardRowsTests.Create(KeyboardRowsTests.Japanese));
        Layout(view);

        AssertAutomation(view, board);

        board.SelectTabCommand.Execute(board.Tabs[^1]);
        await WaitUntilAsync(() => board.Groups.Count >= 2);
        Layout(view);
        board.BeginRenameCommand.Execute(board.Tabs[0]);
        Layout(view);
        view.FindName("TileList").Should().NotBeNull();

        // ウィンドウのキーの割り当て(Ctrl+Tab など)も読み込めることを確かめる。ウィンドウは開かない
        using var shellViewModel = new StashLaunch.Shell.MainWindowViewModel(context.Mediator);
        var window = new StashLaunch.Shell.MainWindow(shellViewModel);
        window.Height.Should().Be(492);
    }

    /// <summary>
    /// 名前と起動するキーが、読み上げのソフトに伝わることを確かめる。
    /// 見えているかどうかも関わるので、画面に出ないウィンドウにつなぐ。フォーカスを移す操作の前に外す。
    /// </summary>
    /// <param name="view">ビュー。</param>
    /// <param name="board">グリッド。1つ目のマスがフォルダ、2つ目が URL で、3つ目からは空き。</param>
    private static void AssertAutomation(StashBoardView view, StashBoardViewModel board)
    {
        using var source = new HwndSource(new HwndSourceParameters { ParentWindow = -3, WindowStyle = 0, Width = 560, Height = 440 }) { RootVisual = view };
        // 空きのマスは伝えない
        var tiles = Descendants(view).OfType<TileBorder>().Select(UIElementAutomationPeer.CreatePeerForElement).ToList();
        tiles.Take(3).Select(peer => (peer.GetName(), peer.GetAcceleratorKey(), peer.IsControlElement()))
            .Should().Equal(("Docs", "Alt+Q", true), (board.Tiles[1].Name, "Alt+W", true), (string.Empty, string.Empty, false));

        // 検索中のようにビューを隠している間は、どのマスも伝えない。戻すと、また伝える
        view.Visibility = Visibility.Collapsed;
        tiles.Should().OnlyContain(peer => !peer.IsControlElement() && !peer.IsContentElement());
        view.Visibility = Visibility.Visible;
        tiles.Count(peer => peer.IsControlElement() && peer.IsContentElement()).Should().Be(2);
        source.RootVisual = null;
    }

    /// <summary>
    /// 要素の中にある要素を、上から順に返す。
    /// </summary>
    /// <param name="parent">要素。</param>
    /// <returns>中の要素。</returns>
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent))
            .Select(i => VisualTreeHelper.GetChild(parent, i))
            .SelectMany(child => Descendants(child).Prepend(child));

    /// <summary>
    /// ビューの配置を今すぐ行う。テンプレートもここで組み立てる。
    /// </summary>
    /// <param name="view">ビュー。</param>
    private static void Layout(FrameworkElement view)
    {
        view.Measure(new Size(560, 440));
        view.Arrange(new Rect(0, 0, 560, 440));
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
    }

    /// <summary>
    /// 条件が満たされるまで待つ。10秒で打ち切る。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <returns>待ち終わり。</returns>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }
    }
}
