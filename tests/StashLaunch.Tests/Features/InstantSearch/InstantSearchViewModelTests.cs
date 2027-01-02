using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.AppIndexing;
using StashLaunch.Features.InstantSearch;
using StashLaunch.Features.ItemExecution;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Tests.Features.StashBoard;

namespace StashLaunch.Tests.Features.InstantSearch;

/// <summary>
/// <see cref="InstantSearchViewModel"/> の、続けて打ったとき、失敗したとき、ウィンドウを隠したときのテスト。
/// </summary>
public sealed class InstantSearchViewModelTests : IDisposable
{
    /// <summary>検索欄の文字列。</summary>
    private readonly Subject<string> _text = new();

    /// <summary>要求の送り先。</summary>
    private readonly FakeMediator _mediator = new();

    /// <summary>テストの対象。</summary>
    private readonly InstantSearchViewModel _search;

    /// <summary>起動したと知らせた回数。</summary>
    private int _launched;

    /// <summary>
    /// UI スレッドの代わりの場所で初期化する。
    /// </summary>
    public InstantSearchViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(new SerialSynchronizationContext());
        _search = new(_mediator, _text, change => change(CancellationToken.None).AsTask(), NullLogger.Instance);
        _search.Launched.Subscribe(_ => _launched++);
    }

    /// <summary>選ぶ行は端で止まり、一覧が空なら動かない。検索欄を空にすると一覧も空になる。</summary>
    [Fact]
    public async Task MoveSelection_端で止まる()
    {
        await Task.Yield();
        await TypeAsync("app");
        _search.SelectedIndex.Value.Should().Be(0);

        _search.MoveSelectionCommand.Execute(-1);
        _search.SelectedIndex.Value.Should().Be(0);
        _search.MoveSelectionCommand.Execute(100);
        _search.SelectedIndex.Value.Should().Be(2);
        _search.Results.Select(row => row.IsSelected.Value).Should().Equal(false, false, true);

        await TypeAsync("該当なし");
        _search.Message.Value.Should().Be("見つかりませんでした。");
        _search.MoveSelectionCommand.Execute(1);
        _search.SelectedIndex.Value.Should().Be(-1);

        await TypeAsync(string.Empty);
        _search.Results.Should().BeEmpty();
        _search.Message.Value.Should().BeEmpty();
        _search.IsActive.Value.Should().BeFalse();
    }

    /// <summary>続けて打ったら最後の入力の結果だけを出し、古い一覧の行は起動しない。</summary>
    [Fact]
    public async Task 続けて打ったら最後の結果だけを出す()
    {
        await Task.Yield();
        await TypeAsync("app");
        var old = _search.Results[0];
        var gate = new TaskCompletionSource();
        _mediator.Gate = gate.Task;

        _text.OnNext("app 1");
        _search.LaunchCommand.Execute(old);
        _search.LaunchSelectedCommand.Execute(Unit.Default);
        _mediator.Gate = Task.CompletedTask;
        await TypeAsync("app 2");
        _search.Results.Select(row => row.Name).Should().Equal("app 2");

        // 古い検索の結果が後から届いても、新しい結果を上書きしない
        gate.SetResult();
        await SettleAsync();

        _search.Results.Select(row => row.Name).Should().Equal("app 2");
        _mediator.Launched.Should().BeEmpty();
    }

    /// <summary>検索に失敗したら、前の一覧を残さず案内を出し、次の入力ではまた検索できる。</summary>
    [Fact]
    public async Task 失敗したら一覧を消し次はまた検索できる()
    {
        await Task.Yield();
        await TypeAsync("app");
        _mediator.Failure = new InvalidOperationException("失敗");

        await TypeAsync("app 1");
        _search.Results.Should().BeEmpty();
        _search.Message.Value.Should().StartWith("検索できませんでした。");

        _mediator.Failure = null;
        await TypeAsync("app 2");
        _search.Results.Should().ContainSingle();
        _search.Message.Value.Should().BeEmpty();
    }

    /// <summary>起動できたら知らせ、できなければ理由を出す。起動の途中にウィンドウを隠したら、次のウィンドウには反映しない。</summary>
    [Fact]
    public async Task Launch_結果を今のウィンドウだけに反映する()
    {
        await Task.Yield();
        await TypeAsync("app 1");
        _search.LaunchSelectedCommand.Execute(Unit.Default);
        await SettleAsync();
        _launched.Should().Be(1);

        _mediator.LaunchResult = new(false, false, "理由");
        _search.LaunchSelectedCommand.Execute(Unit.Default);
        await SettleAsync();
        _launched.Should().Be(1);
        _search.Message.Value.Should().Be("「app 1」を開けません。理由");

        var gate = new TaskCompletionSource();
        _mediator.Gate = gate.Task;
        _search.LaunchSelectedCommand.Execute(Unit.Default);
        _search.Reset();
        gate.SetResult();
        await SettleAsync();
        _search.Message.Value.Should().BeEmpty();
        _search.Results.Should().BeEmpty();
    }

    /// <summary>候補を読む途中でウィンドウを隠したら、その候補を残さず、次に打ったときに読み直す。不完全な候補も残さない。</summary>
    [Fact]
    public async Task 候補を読み直す()
    {
        await Task.Yield();
        await TypeAsync("app");
        await TypeAsync("app 1");
        _mediator.ContextCount.Should().Be(1);

        _search.Reset();
        _mediator.IsComplete = false;
        await TypeAsync("app");
        await TypeAsync("app 1");
        _mediator.ContextCount.Should().Be(3);
    }

    /// <summary>
    /// 対象を破棄する。
    /// </summary>
    public void Dispose()
    {
        _search.Dispose();
        _text.Dispose();
        SynchronizationContext.SetSynchronizationContext(null);
    }

    /// <summary>
    /// 文字を打ち、検索が終わるのを待つ。
    /// </summary>
    /// <param name="text">検索欄の文字列。</param>
    /// <returns>待ち終わり。</returns>
    private async Task TypeAsync(string text)
    {
        _text.OnNext(text);
        await SettleAsync();
    }

    /// <summary>
    /// 続きの処理がすべて終わるのを待つ。
    /// </summary>
    /// <returns>待ち終わり。</returns>
    private static async Task SettleAsync() => await Task.Delay(50);

    /// <summary>
    /// 3つのアプリを候補にする送り先。
    /// </summary>
    private sealed class FakeMediator : IMediator
    {
        /// <summary>結果を返す前に待つもの。</summary>
        public Task Gate { get; set; } = Task.CompletedTask;

        /// <summary>検索で投げる例外。</summary>
        public Exception? Failure { get; set; }

        /// <summary>起動の結果。</summary>
        public LaunchResult LaunchResult { get; set; } = LaunchResult.Success;

        /// <summary>候補を読み切れたことにするかどうか。</summary>
        public bool IsComplete { get; set; } = true;

        /// <summary>候補を読んだ回数。</summary>
        public int ContextCount { get; private set; }

        /// <summary>起動を頼まれた項目。</summary>
        public List<string> Launched { get; } = [];

        /// <summary>
        /// 起動を記録し、決めた結果を返す。
        /// </summary>
        public async ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        {
            Launched.Add(((LaunchItemCommand)(object)command).Item.DisplayName);
            await Gate;
            return (TResult)(object)LaunchResult;
        }

        /// <summary>
        /// 候補、検索の結果、アイコンを返す。
        /// </summary>
        public async ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
        {
            await Gate;
            switch ((object)query)
            {
                case GetSearchContextQuery:
                    ContextCount++;
                    var candidates = Enumerable.Range(1, 3).Select(i => new SearchCandidate(new IndexEntry(StashItemKind.App, $"{i}", $"app {i}", string.Empty), $"app {i}", false, 0)).ToList();
                    return (TResult)(object)new SearchContext(candidates, IsComplete);
                case SearchItemsQuery search:
                    if (Failure is not null)
                        throw Failure;
                    return (TResult)await new SearchItemsQueryHandler().HandleAsync(search, cancellationToken);
                default:
                    return default!;
            }
        }
    }
}
