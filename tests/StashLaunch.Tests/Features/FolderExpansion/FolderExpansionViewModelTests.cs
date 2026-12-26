using StashLaunch.Features.FolderExpansion;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Tests.Features.StashBoard;
using System.Windows.Input;

namespace StashLaunch.Tests.Features.FolderExpansion;

/// <summary>
/// <see cref="FolderExpansionViewModel"/> のテスト。中身の読み込みは、テストが決めた結果を返すものに差し替える。
/// </summary>
public class FolderExpansionViewModelTests
{
    /// <summary>応答の遅い子のフォルダから戻ったら、その読み込みが終わっていなくても、すぐに次のクリックを受け付ける。</summary>
    [Fact]
    public async Task OpenEntry_遅いフォルダから戻った後のクリックを受け付ける()
    {
        var mediator = new FakeMediator();
        var slow = mediator.Hold(@"C:\root\slow");
        mediator.Set(@"C:\root", Folder(@"C:\root\slow"), File(@"C:\root\a.txt"));
        var launched = new List<string>();
        using var expansion = await OpenAsync(mediator, @"C:\root", launched);

        Execute(expansion.OpenEntryCommand, expansion.Entries[0]);
        await WaitUntilAsync(() => mediator.Requested.Contains(@"C:\root\slow"));
        expansion.GoBack().Should().BeTrue();
        await WaitUntilAsync(() => expansion.Entries.Count == 2);
        await Task.Delay(50);
        Execute(expansion.OpenEntryCommand, expansion.Entries[1]);
        await Task.Delay(50);
        slow.SetResult(new([File(@"C:\root\slow\old.txt")], false, string.Empty));
        await Task.Delay(50);

        launched.Should().Equal(@"C:\root\a.txt");
        expansion.Entries.Select(entry => entry.Name).Should().Equal("slow", "a.txt");
        expansion.Title.Value.Should().Be("root");
    }

    /// <summary>後から開いたフォルダの中身を、先に開いたフォルダの遅れた結果で置き換えない。</summary>
    [Fact]
    public async Task Enter_先に開いたフォルダの遅れた結果を捨てる()
    {
        var mediator = new FakeMediator();
        var slow = mediator.Hold(@"C:\root\A");
        mediator.Set(@"C:\root", Folder(@"C:\root\A"), Folder(@"C:\root\B"));
        mediator.Set(@"C:\root\B", File(@"C:\root\B\b.txt"));
        using var expansion = await OpenAsync(mediator, @"C:\root", []);

        expansion.EnterSelected().Should().BeTrue();
        expansion.GoBack();
        await WaitUntilAsync(() => expansion.Entries.Count == 2);
        expansion.MoveSelection(1);
        expansion.EnterSelected();
        await WaitUntilAsync(() => expansion.Entries.Count == 1);
        slow.SetResult(new([File(@"C:\root\A\a.txt")], false, string.Empty));
        await Task.Delay(50);

        expansion.Entries.Select(entry => entry.Name).Should().Equal("b.txt");
        expansion.Title.Value.Should().Be("B");
    }

    /// <summary>読み込みの途中で閉じると、読み込みを取り消し、遅れて届いた結果で例外を出さない。</summary>
    [Fact]
    public async Task Dispose_読み込みを取り消して結果を捨てる()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        await Task.Yield();
        var mediator = new FakeMediator();
        var slow = mediator.Hold(@"C:\root");
        var expansion = new FolderExpansionViewModel(mediator, _ => ValueTask.CompletedTask);
        var opening = expansion.OpenAsync(@"C:\root");

        expansion.Dispose();
        slow.SetResult(new([File(@"C:\root\a.txt")], false, string.Empty));
        await opening.WaitAsync(TimeSpan.FromSeconds(5));

        mediator.LastToken.IsCancellationRequested.Should().BeTrue();
        expansion.Entries.Should().BeEmpty();
    }

    /// <summary>中身の数や読み取りの結果に合わせて、案内と選ぶ位置を決める。</summary>
    /// <param name="count">中身の数。</param>
    /// <param name="isTruncated">上限で打ち切ったかどうか。</param>
    /// <param name="error">読めなかった理由。</param>
    /// <param name="message">期待する案内。</param>
    [Theory]
    [InlineData(0, false, "", "空のフォルダです。")]
    [InlineData(1, false, "", "")]
    [InlineData(300, true, "", "多いため、先頭の 300 件だけを出しています。")]
    [InlineData(0, false, "フォルダを開けませんでした。", "フォルダを開けませんでした。")]
    public async Task Open_中身に合わせて案内する(int count, bool isTruncated, string error, string message)
    {
        var mediator = new FakeMediator();
        var contents = Enumerable.Range(0, count).Select(i => File($@"C:\root\{i}.txt")).ToList();
        mediator.Hold(@"C:\root").SetResult(new(contents, isTruncated, error));

        using var expansion = await OpenAsync(mediator, @"C:\root", []);

        expansion.Message.Value.Should().Be(message);
        expansion.Entries.Should().HaveCount(count);
        expansion.SelectedIndex.Value.Should().Be(count > 0 ? 0 : -1);
        expansion.CanGoBack.Value.Should().BeFalse();
    }

    /// <summary>選ぶ位置は両端で止まり、ファイルへは入らず、最初のフォルダより上へは戻らない。</summary>
    [Fact]
    public async Task MoveSelection_両端で止まる()
    {
        var mediator = new FakeMediator();
        mediator.Set(@"C:\root", File(@"C:\root\a"), File(@"C:\root\b"), File(@"C:\root\c"));
        mediator.Set(@"C:\empty");
        using var expansion = await OpenAsync(mediator, @"C:\root", []);

        expansion.MoveSelection(10);
        var last = expansion.SelectedIndex.Value;
        expansion.MoveSelection(-10);
        var first = expansion.SelectedIndex.Value;
        var entered = expansion.EnterSelected();
        var wentBack = expansion.GoBack();
        var requests = mediator.Requested.Count;
        await expansion.OpenAsync(@"C:\empty");
        expansion.MoveSelection(1);

        last.Should().Be(2);
        first.Should().Be(0);
        entered.Should().BeFalse();
        wentBack.Should().BeFalse();
        requests.Should().Be(1);
        expansion.SelectedIndex.Value.Should().Be(-1);
    }

    /// <summary>
    /// フォルダを開いた ViewModel を作る。この後は、テストも ViewModel も 1 つずつ順に動く。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="folder">開くフォルダ。</param>
    /// <param name="launched">起動した対象を足す一覧。</param>
    /// <returns>ViewModel。</returns>
    private static Task<FolderExpansionViewModel> OpenAsync(FakeMediator mediator, string folder, List<string> launched)
    {
        // async メソッドの中で設定すると、戻るときに元へ戻り、呼び出し元のテストが別のスレッドで動くので、ここで設定する
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        return OpenCoreAsync(mediator, folder, launched);
    }

    /// <summary>
    /// フォルダを開いた ViewModel を作る。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="folder">開くフォルダ。</param>
    /// <param name="launched">起動した対象を足す一覧。</param>
    /// <returns>ViewModel。</returns>
    private static async Task<FolderExpansionViewModel> OpenCoreAsync(FakeMediator mediator, string folder, List<string> launched)
    {
        await Task.Yield();
        var expansion = new FolderExpansionViewModel(mediator, item =>
        {
            launched.Add(item.Target);
            return ValueTask.CompletedTask;
        });
        await expansion.OpenAsync(folder);
        return expansion;
    }

    /// <summary>
    /// フォルダの 1 件を作る。
    /// </summary>
    /// <param name="path">パス。</param>
    /// <returns>1 件。</returns>
    private static FolderEntry Folder(string path) => new(StashItemKind.Folder, path, System.IO.Path.GetFileName(path));

    /// <summary>
    /// ファイルの 1 件を作る。
    /// </summary>
    /// <param name="path">パス。</param>
    /// <returns>1 件。</returns>
    private static FolderEntry File(string path) => new(StashItemKind.File, path, System.IO.Path.GetFileName(path));

    /// <summary>
    /// コマンドを実行する。
    /// </summary>
    /// <param name="command">コマンド。</param>
    /// <param name="parameter">引数。</param>
    private static void Execute(ICommand command, object? parameter) => command.Execute(parameter);

    /// <summary>
    /// 条件が満たされるまで待つ。5 秒で打ち切る。
    /// </summary>
    /// <param name="condition">条件。</param>
    /// <returns>待ち終わり。</returns>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("条件が満たされませんでした。");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// フォルダごとに、テストが決めた中身を返す送り先。取り消しの通知は、応答しない場所と同じく無視する。
    /// </summary>
    private sealed class FakeMediator : IMediator
    {
        /// <summary>フォルダごとの結果。</summary>
        private readonly Dictionary<string, TaskCompletionSource<FolderContents>> _contents = [];

        /// <summary>読み込みを頼まれたフォルダ。</summary>
        public List<string> Requested { get; } = [];

        /// <summary>最後に受け取った、取り消しの通知。</summary>
        public CancellationToken LastToken { get; private set; }

        /// <summary>
        /// フォルダの結果を、後から決められるようにする。
        /// </summary>
        /// <param name="folder">フォルダ。</param>
        /// <returns>結果を決めるもの。</returns>
        public TaskCompletionSource<FolderContents> Hold(string folder) =>
            _contents[folder] = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// フォルダの中身を決める。
        /// </summary>
        /// <param name="folder">フォルダ。</param>
        /// <param name="entries">中身。</param>
        public void Set(string folder, params FolderEntry[] entries) => Hold(folder).SetResult(new(entries, false, string.Empty));

        /// <summary>
        /// 使わない。
        /// </summary>
        public ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        /// <summary>
        /// 決めた中身を返す。
        /// </summary>
        public async ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
        {
            var folder = ((ExpandFolderQuery)(object)query).Folder;
            Requested.Add(folder);
            LastToken = cancellationToken;
            return (TResult)(object)await _contents[folder].Task;
        }
    }
}
