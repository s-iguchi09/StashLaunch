using R3;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using System.Collections.ObjectModel;
using System.IO;

namespace StashLaunch.Features.FolderExpansion;

/// <summary>
/// 展開したフォルダの中の 1 件の ViewModel。
/// </summary>
/// <param name="Entry">フォルダの中の 1 件。</param>
public sealed record FolderEntryViewModel(FolderEntry Entry)
{
    /// <summary>表示する名前。</summary>
    public string Name => Entry.Name;

    /// <summary>フォルダかどうか。</summary>
    public bool IsFolder => Entry.Kind == StashItemKind.Folder;

    /// <summary>名前の前に出す文字(Segoe Fluent Icons)。</summary>
    public string Glyph => IsFolder ? "\uE8B7" : "\uE7C3";

    /// <summary>キーボードで選んでいるかどうか。</summary>
    public BindableReactiveProperty<bool> IsSelected { get; } = new();
}

/// <summary>
/// フォルダの中身を、エクスプローラーを開かずに見せる ViewModel。下のフォルダへ入ったり、戻ったりできる。
/// </summary>
public sealed class FolderExpansionViewModel : IDisposable
{
    /// <summary>要求の送り先。</summary>
    private readonly IMediator _mediator;

    /// <summary>開いた項目を起動する処理。</summary>
    private readonly Func<StashItem, ValueTask> _launch;

    /// <summary>入ったフォルダの道筋。最初が展開したフォルダ。</summary>
    private readonly Stack<string> _folders = new();

    /// <summary>まとめて破棄するものの一覧。</summary>
    private DisposableBag _disposables;

    /// <summary>読み込みの世代。古い読み込みの結果を捨てるために使う。</summary>
    private int _generation;

    /// <summary>今の読み込みを取り消すためのもの。別のフォルダへ移ったときや閉じたときに取り消す。</summary>
    private CancellationTokenSource? _loading;

    /// <summary>
    /// 要求の送り先を指定して初期化する。
    /// </summary>
    /// <param name="mediator">要求の送り先。</param>
    /// <param name="launch">開いた項目を起動する処理。</param>
    public FolderExpansionViewModel(IMediator mediator, Func<StashItem, ValueTask> launch)
    {
        _mediator = mediator;
        _launch = launch;
        Title = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        Message = new BindableReactiveProperty<string>(string.Empty).AddTo(ref _disposables);
        SelectedIndex = new BindableReactiveProperty<int>(-1).AddTo(ref _disposables);
        CanGoBack = new BindableReactiveProperty<bool>().AddTo(ref _disposables);
        OpenEntryCommand = new ReactiveCommand<FolderEntryViewModel>().AddTo(ref _disposables);
        OpenEntryCommand.SubscribeAwait((entry, _) => OpenEntryAsync(entry), AwaitOperation.Drop).AddTo(ref _disposables);
        BackCommand = new ReactiveCommand<Unit>().AddTo(ref _disposables);
        BackCommand.Subscribe(_ => GoBack()).AddTo(ref _disposables);
        SelectedIndex.Subscribe(index =>
        {
            for (var i = 0; i < Entries.Count; i++)
                Entries[i].IsSelected.Value = i == index;
        }).AddTo(ref _disposables);
    }

    /// <summary>今見ているフォルダの名前。</summary>
    public BindableReactiveProperty<string> Title { get; }

    /// <summary>空のときや開けなかったときの案内。無ければ空。</summary>
    public BindableReactiveProperty<string> Message { get; }

    /// <summary>今見ているフォルダの中身。</summary>
    public ObservableCollection<FolderEntryViewModel> Entries { get; } = [];

    /// <summary>キーボードで選んでいる項目の位置。選んでいなければ -1。</summary>
    public BindableReactiveProperty<int> SelectedIndex { get; }

    /// <summary>上のフォルダへ戻れるかどうか。</summary>
    public BindableReactiveProperty<bool> CanGoBack { get; }

    /// <summary>クリックした項目を開くコマンド。フォルダなら中へ入り、ファイルなら起動する。</summary>
    public ReactiveCommand<FolderEntryViewModel> OpenEntryCommand { get; }

    /// <summary>上のフォルダへ戻るコマンド。</summary>
    public ReactiveCommand<Unit> BackCommand { get; }

    /// <summary>
    /// 最初のフォルダを開く。
    /// </summary>
    /// <param name="folder">フォルダの絶対パス。</param>
    /// <returns>読み込みの完了。</returns>
    public Task OpenAsync(string folder)
    {
        _folders.Clear();
        return EnterAsync(folder);
    }

    /// <summary>
    /// 選ぶ項目を動かす。
    /// </summary>
    /// <param name="offset">動かす量。</param>
    public void MoveSelection(int offset)
    {
        if (Entries.Count == 0)
            return;
        SelectedIndex.Value = SelectedIndex.Value < 0 ? 0 : Math.Clamp(SelectedIndex.Value + offset, 0, Entries.Count - 1);
    }

    /// <summary>
    /// 選んでいるフォルダの中へ入る。
    /// </summary>
    /// <returns>入ったら <see langword="true"/>。フォルダを選んでいなければ <see langword="false"/>。</returns>
    public bool EnterSelected()
    {
        if (Selected is not { IsFolder: true } entry)
            return false;
        _ = EnterAsync(entry.Entry.Path);
        return true;
    }

    /// <summary>
    /// 上のフォルダへ戻る。
    /// </summary>
    /// <returns>戻ったら <see langword="true"/>。最初のフォルダなら <see langword="false"/>(閉じる合図)。</returns>
    public bool GoBack()
    {
        if (_folders.Count <= 1)
            return false;
        _folders.Pop();
        _ = LoadAsync(_folders.Peek());
        return true;
    }

    /// <summary>
    /// 選んでいる項目を起動する。フォルダならエクスプローラーで開く。
    /// </summary>
    /// <returns>起動の完了。</returns>
    public ValueTask LaunchSelectedAsync() =>
        Selected is { } entry ? _launch(ToItem(entry.Entry)) : ValueTask.CompletedTask;

    /// <summary>
    /// 購読とプロパティを破棄する。
    /// </summary>
    public void Dispose()
    {
        _generation++;
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
        foreach (var entry in Entries)
            entry.IsSelected.Dispose();
        _disposables.Dispose();
    }

    /// <summary>選んでいる項目。選んでいなければ <see langword="null"/>。</summary>
    private FolderEntryViewModel? Selected =>
        SelectedIndex.Value >= 0 && SelectedIndex.Value < Entries.Count ? Entries[SelectedIndex.Value] : null;

    /// <summary>
    /// クリックした項目を開く。
    /// </summary>
    /// <param name="entry">項目。</param>
    /// <returns>処理の完了。</returns>
    private async ValueTask OpenEntryAsync(FolderEntryViewModel entry)
    {
        if (entry.IsFolder)
        {
            await EnterAsync(entry.Entry.Path);
            return;
        }

        await _launch(ToItem(entry.Entry));
    }

    /// <summary>
    /// 下のフォルダへ入る。
    /// </summary>
    /// <param name="folder">フォルダの絶対パス。</param>
    /// <returns>読み込みの完了。</returns>
    private Task EnterAsync(string folder)
    {
        _folders.Push(folder);
        return LoadAsync(folder);
    }

    /// <summary>
    /// フォルダの中身を読んで並べる。
    /// </summary>
    /// <param name="folder">フォルダの絶対パス。</param>
    /// <returns>読み込みの完了。</returns>
    private async Task LoadAsync(string folder)
    {
        var generation = ++_generation;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        Title.Value = string.IsNullOrEmpty(name) ? folder : name;
        CanGoBack.Value = _folders.Count > 1;
        Message.Value = "読み込んでいます…";
        Replace([]);

        // 遅いネットワークの場所を読んでいる途中で移ったら、不要になった読み込みを止める
        _loading?.Cancel();
        _loading?.Dispose();
        var loading = _loading = new CancellationTokenSource();
        FolderContents contents;
        try
        {
            // 応答の無い場所では、取り消しても読み込みがすぐには終わらない。待ち続けると次のクリックを受け付けられないので、待つのをやめる
            contents = await _mediator.QueryAsync(new ExpandFolderQuery(folder), loading.Token).AsTask().WaitAsync(loading.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (generation != _generation)
            return;

        Replace(contents.Entries);
        Message.Value = contents.Error.Length > 0 ? contents.Error
            : contents.Entries.Count == 0 ? "空のフォルダです。"
            : contents.IsTruncated ? $"多いため、先頭の {contents.Entries.Count} 件だけを出しています。"
            : string.Empty;
    }

    /// <summary>
    /// 並べる項目を置き換え、先頭を選ぶ。
    /// </summary>
    /// <param name="entries">項目。</param>
    private void Replace(IReadOnlyList<FolderEntry> entries)
    {
        foreach (var entry in Entries)
            entry.IsSelected.Dispose();
        Entries.Clear();
        foreach (var entry in entries)
            Entries.Add(new(entry));
        SelectedIndex.Value = -1;
        SelectedIndex.Value = Entries.Count > 0 ? 0 : -1;
    }

    /// <summary>
    /// 起動できるよう、Stash の項目の形にする。登録はしていないので ID は 0。
    /// </summary>
    /// <param name="entry">フォルダの中の 1 件。</param>
    /// <returns>Stash の項目の形。</returns>
    private static StashItem ToItem(FolderEntry entry) => new(0, 0, entry.Kind, entry.Path, entry.Name, 0);
}
