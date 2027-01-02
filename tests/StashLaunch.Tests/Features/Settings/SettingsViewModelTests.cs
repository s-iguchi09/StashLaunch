using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Features.Startup;
using StashLaunch.Shared;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shell;
using StashLaunch.Tests.Features.Startup;
using System.IO;

namespace StashLaunch.Tests.Features.Settings;

/// <summary>
/// <see cref="SettingsViewModel"/> と、設定画面を開く要求のテスト。
/// </summary>
public sealed class SettingsViewModelTests : IDisposable
{
    /// <summary>設定を置くフォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>設定の保存先。</summary>
    private readonly SettingsStore _store;

    /// <summary>ウィンドウを開いた回数を数える偽物。</summary>
    private readonly FakeSettingsWindow _window = new();

    /// <summary>ランチャーを隠した回数を数える偽物。</summary>
    private readonly FakeLauncherWindow _launcher = new();

    /// <summary>選んだことにするフォルダを返す偽物。</summary>
    private readonly FakeFolderPicker _picker = new();

    /// <summary>前のキーへ戻したことの知らせ。</summary>
    private readonly HotkeyFallbackNotifier _fallback = new();

    /// <summary>Windows の起動時に始める登録の偽物。</summary>
    private readonly FakeStartupEntry _startup = new();

    /// <summary>サービス。</summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// 空のフォルダに設定を作り、ハンドラーを登録する。
    /// </summary>
    public SettingsViewModelTests()
    {
        var paths = new AppPaths(Path.Combine(_directory.Path, "data"));
        _store = new SettingsStore(paths, NullLogger<SettingsStore>.Instance);
        _store.Load();

        var services = new ServiceCollection();
        services.AddSingleton(paths);
        services.AddSingleton(_store);
        services.AddSingleton<ISettingsWindow>(_window);
        services.AddSingleton<IStartupEntry>(_startup);
        services.AddSingleton<ILauncherWindow>(_launcher);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddMediator(typeof(SettingsStore).Assembly);
        _services = services.BuildServiceProvider();
    }

    /// <summary>要求の送り先。</summary>
    private IMediator Mediator => _services.GetRequiredService<IMediator>();

    /// <summary>ライセンスは、初めて開いたときに読む。</summary>
    [Fact]
    public async Task Licenses_開いたときに読む()
    {
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.Licenses.Value.Should().BeEmpty();

        viewModel.ShowsLicenses.Value = true;

        await WaitUntilAsync(() => viewModel.Licenses.Value.Contains("Apache License"));
    }

    /// <summary>正しいホットキーを書いたら、少し待ってから保存し、変わったことを知らせる。</summary>
    [Fact]
    public async Task ShowHotkey_正しいホットキーを保存する()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        var changed = new List<AppSettings>();
        using var subscription = _store.Changed.Subscribe(s => changed.Add(s));

        viewModel.ShowHotkey.Value = "Ctrl+Alt+";
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+K");

        viewModel.HotkeyError.Value.Should().BeEmpty();
        changed.Select(s => s.ShowHotkey).Should().Equal("Ctrl+Alt+K");
    }

    /// <summary>Windows の起動時に始める設定を変えられなければ、チェックを元に戻して理由を出す。</summary>
    [Fact]
    public async Task StartsWithWindows_変えられなければ元に戻す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        _startup.FailsToWrite = true;
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.StartsWithWindows.Value = true;
        await WaitUntilAsync(() => viewModel.StartupMessage.Value.Length > 0);

        viewModel.StartsWithWindows.Value.Should().BeFalse();
    }

    /// <summary>登録するホットキーを変えたら保存し、空にしたら、使わない設定として保存する。</summary>
    [Fact]
    public async Task StashHotkey_保存し空なら使わない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.StashHotkey.Value.Should().Be("Ctrl+Alt+P");
        viewModel.StashHotkey.Value = " Ctrl+Alt+K ";
        await WaitUntilAsync(() => _store.Current.StashHotkey == "Ctrl+Alt+K");
        viewModel.StashHotkey.Value = "";
        await viewModel.FlushAsync();

        _store.Current.StashHotkey.Should().BeEmpty();
        viewModel.StashHotkeyError.Value.Should().BeEmpty();
    }

    /// <summary>登録するホットキーの書き方が正しくないときは、保存せずに知らせる。</summary>
    [Fact]
    public async Task StashHotkey_正しくなければ保存しない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.StashHotkey.Value = "P";
        await viewModel.FlushAsync();

        viewModel.StashHotkeyError.Value.Should().NotBeEmpty();
        _store.Current.StashHotkey.Should().Be("Ctrl+Alt+P");
    }

    /// <summary>2つのホットキーに同じキーは入れられない。もう一方を変えて空いたら、残っている入力を保存する。</summary>
    [Fact]
    public async Task StashHotkey_ウィンドウを開くホットキーと同じなら空くまで保存しない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.StashHotkey.Value = "shift+alt+space";
        await viewModel.FlushAsync();
        viewModel.StashHotkeyError.Value.Should().NotBeEmpty();
        _store.Current.StashHotkey.Should().Be("Ctrl+Alt+P");

        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await viewModel.FlushAsync();

        viewModel.StashHotkeyError.Value.Should().BeEmpty();
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+K");
        _store.Current.StashHotkey.Should().Be("shift+alt+space");
    }

    /// <summary>画面の隅と端を選ぶか外すと、ほかの場所を残して保存する。</summary>
    [Fact]
    public async Task SummonPlaces_選んだ場所を追加し外した場所を除いて保存する()
    {
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.SummonPlaces.Where(choice => choice.IsSelected.Value).Select(choice => choice.Label).Should().Equal("左上の隅");

        viewModel.SummonByMouse.Value = true;
        viewModel.SummonPlaces.Single(choice => choice.Label == "右の端").IsSelected.Value = true;
        await viewModel.FlushAsync();
        _store.Current.SummonByMouse.Should().BeTrue();
        _store.Current.SummonPlaces.Should().Equal(ScreenPlace.TopLeft, ScreenPlace.Right);

        viewModel.SummonPlaces.Single(choice => choice.Label == "左上の隅").IsSelected.Value = false;
        await viewModel.FlushAsync();
        _store.Current.SummonPlaces.Should().Equal(ScreenPlace.Right);
    }

    /// <summary>ウィンドウを開くホットキーの設定を読み取れないときは、代わりに使っている既定のキーと同じキーを断る。直して空いたら保存する。</summary>
    [Fact]
    public async Task StashHotkey_ウィンドウを開くホットキーを読み取れなければ既定のキーと比べる()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        _store.Save(_store.Current with { ShowHotkey = "foo" });
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.StashHotkey.Value = AppSettings.DefaultShowHotkey;
        await viewModel.FlushAsync();
        viewModel.StashHotkeyError.Value.Should().NotBeEmpty();
        _store.Current.StashHotkey.Should().Be("Ctrl+Alt+P");

        viewModel.ShowHotkey.Value = "Ctrl+Alt+F6";
        await viewModel.FlushAsync();

        viewModel.StashHotkeyError.Value.Should().BeEmpty();
        _store.Current.StashHotkey.Should().Be(AppSettings.DefaultShowHotkey);
    }

    /// <summary>ウィンドウを開くホットキーが前のキーへ戻り、登録するホットキーと同じになったら、本体が登録するほうも前のキーに戻す。それを欄で知らせ、保存し直さない。</summary>
    [Fact]
    public async Task FellBack_登録するホットキーと同じになったら戻す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        // ほかのアプリが使っているキーとして、前のキーへ戻す
        using var subscription = _store.Changed.Where(s => s.ShowHotkey == "Ctrl+Alt+F5").Subscribe(_ =>
        {
            _store.Update(s => s with { ShowHotkey = AppSettings.DefaultShowHotkey });
            _fallback.Report("Ctrl+Alt+F5", AppSettings.DefaultShowHotkey);
        });

        // 常駐の処理が、2つが同じキーになったので、登録するほうを前のキーに戻したとする
        using var duplicated = _store.Changed.Where(s => s.ShowHotkey == s.StashHotkey).Subscribe(_ =>
        {
            _store.Update(s => s with { StashHotkey = "Ctrl+Alt+P" });
            _fallback.ReportStash(AppSettings.DefaultShowHotkey, "Ctrl+Alt+P");
        });
        viewModel.StashHotkey.Value = AppSettings.DefaultShowHotkey;
        await viewModel.FlushAsync();
        viewModel.ShowHotkey.Value = "Ctrl+Alt+F5";
        await viewModel.FlushAsync();
        await WaitUntilAsync(() => viewModel.StashHotkeyError.Value.Length > 0 && viewModel.HotkeyError.Value.Length > 0);
        await viewModel.FlushAsync();

        _store.Current.ShowHotkey.Should().Be(AppSettings.DefaultShowHotkey);
        _store.Current.StashHotkey.Should().Be("Ctrl+Alt+P");
    }

    /// <summary>ウィンドウを開くホットキーに、登録するホットキーと同じキーは入れられない。登録するほうを使わなくしたら保存する。</summary>
    [Fact]
    public async Task ShowHotkey_登録するホットキーと同じなら空くまで保存しない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.ShowHotkey.Value = "Ctrl+Alt+P";
        await viewModel.FlushAsync();
        viewModel.HotkeyError.Value.Should().NotBeEmpty();
        _store.Current.ShowHotkey.Should().Be(AppSettings.DefaultShowHotkey);

        viewModel.StashHotkey.Value = "";
        await viewModel.FlushAsync();

        viewModel.HotkeyError.Value.Should().BeEmpty();
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+P");
        _store.Current.StashHotkey.Should().BeEmpty();
    }

    /// <summary>入力の後の待ち時間の途中で閉じても、打ったホットキーと、保存を待っている変更を保存する。</summary>
    [Fact]
    public async Task FlushAsync_待ち時間の途中でも保存する()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.ShowHotkey.Value = "Ctrl+Alt+J";
        viewModel.ShowRecentTab.Value = false;
        await viewModel.FlushAsync();
        viewModel.Dispose();

        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+J");
        _store.Current.ShowRecentTab.Should().BeFalse();
    }

    /// <summary>登録できずに前のキーへ戻されたホットキーは、ウィンドウを閉じるときに保存し直さない。</summary>
    [Fact]
    public async Task FlushAsync_戻されたホットキーは保存し直さない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var previous = _store.Current.ShowHotkey;
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+K");

        // 常駐の処理が、登録できなかったキーを前のキーに戻したとする
        _store.Save(_store.Current with { ShowHotkey = previous });
        var saved = await viewModel.FlushAsync();
        viewModel.Dispose();

        saved.Should().BeTrue();
        _store.Current.ShowHotkey.Should().Be(previous);
    }

    /// <summary>戻されたホットキーでも、打ち直した直後に閉じたら、打ち直したものとして保存を試みる。</summary>
    [Fact]
    public async Task FlushAsync_打ち直した直後なら戻されたホットキーも保存する()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var previous = _store.Current.ShowHotkey;
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+K");
        _store.Save(_store.Current with { ShowHotkey = previous });

        viewModel.ShowHotkey.Value = "Ctrl+Alt+";
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        var saved = await viewModel.FlushAsync();
        viewModel.Dispose();

        saved.Should().BeTrue();
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+K");
    }

    /// <summary>前のキーへ戻したと知らされたら、入力欄を前のキーにしてお知らせを出し、保存し直さない。</summary>
    [Fact]
    public async Task FellBack_入力欄を前のキーに戻す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var previous = _store.Current.ShowHotkey;
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+K");

        // 常駐の処理が、登録できなかったキーを前のキーに戻し、ファイルには別のキーを残したとする
        _store.Save(_store.Current with { ShowHotkey = "Ctrl+Alt+L" });
        _fallback.Report("Ctrl+Alt+K", previous);
        await WaitUntilAsync(() => viewModel.ShowHotkey.Value == previous);
        var saved = await viewModel.FlushAsync();
        viewModel.Dispose();

        saved.Should().BeTrue();
        viewModel.HotkeyError.Value.Should().Contain("Ctrl+Alt+K");
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+L");
    }

    /// <summary>前のキーへ戻したと知らされる前に打ち直していたら、打ち直したものを消さない。</summary>
    [Fact]
    public async Task FellBack_打ち直した入力は消さない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var previous = _store.Current.ShowHotkey;
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+K");

        viewModel.ShowHotkey.Value = "Ctrl+Alt+J";
        _fallback.Report("Ctrl+Alt+K", previous);
        await WaitUntilAsync(() => viewModel.HotkeyError.Value.Length > 0);
        await viewModel.FlushAsync();
        viewModel.Dispose();

        viewModel.ShowHotkey.Value.Should().Be("Ctrl+Alt+J");
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+J");
    }

    /// <summary>前のキーへ戻したと知らされる前に、ほかのキーを保存していたら、そのキーを入力欄に残す。</summary>
    [Fact]
    public async Task FellBack_後から保存したキーは戻さない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var previous = _store.Current.ShowHotkey;
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.ShowHotkey.Value = "Ctrl+Alt+K";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+K");
        viewModel.ShowHotkey.Value = "Ctrl+Alt+J";
        await WaitUntilAsync(() => _store.Current.ShowHotkey == "Ctrl+Alt+J");

        // K の登録に失敗した知らせが、J を保存した後に届いたとする
        _fallback.Report("Ctrl+Alt+K", previous);
        await Task.Delay(100);
        viewModel.Dispose();

        viewModel.ShowHotkey.Value.Should().Be("Ctrl+Alt+J");
        viewModel.HotkeyError.Value.Should().BeEmpty();
    }

    /// <summary>正しくないホットキーは保存せず、お知らせを出す。</summary>
    [Fact]
    public async Task ShowHotkey_正しくないホットキーは保存しない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.ShowHotkey.Value = "K";
        await WaitUntilAsync(() => viewModel.HotkeyError.Value.Length > 0);

        _store.Current.ShowHotkey.Should().Be(AppSettings.DefaultShowHotkey);
    }

    /// <summary>選択肢や切り替えを変えると、その項目だけを保存する。</summary>
    [Fact]
    public async Task 選択肢を変えると保存する()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.Columns.Value = 8;
        viewModel.TileSize.Value = TileSize.Large;
        viewModel.ShowRecentTab.Value = false;
        await WaitUntilAsync(() => !_store.Current.ShowRecentTab);

        _store.Current.Columns.Should().Be(8);
        _store.Current.Rows.Should().Be(AppSettings.DefaultRows);
        _store.Current.TileSize.Should().Be(TileSize.Large);
        _store.Current.ShowFrequentTab.Should().BeTrue();
    }

    /// <summary>検索の対象のフォルダは、選んだものを追加し、追加してあるものは追加せず、外せる。</summary>
    [Fact]
    public async Task フォルダを追加して外す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        using var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        var folder = Path.Combine(_directory.Path, "Docs");

        _picker.Next = folder;
        viewModel.AddFolderCommand.Execute(Unit.Default);
        _picker.Next = folder.ToUpperInvariant();
        viewModel.AddFolderCommand.Execute(Unit.Default);
        _picker.Next = null;
        viewModel.AddFolderCommand.Execute(Unit.Default);
        await WaitUntilAsync(() => _store.Current.IndexFolders.Count == 1);
        var added = viewModel.IndexFolders.ToList();

        viewModel.RemoveFolderCommand.Execute(folder);
        await WaitUntilAsync(() => _store.Current.IndexFolders.Count == 0);

        added.Should().Equal(folder);
        viewModel.IndexFolders.Should().BeEmpty();
    }

    /// <summary>保存できなかった変更は、ほかの項目を保存できても失敗のままにし、次の保存で当て直す。</summary>
    [Fact]
    public async Task 保存できなかった変更は次の保存で当て直す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        // 書き出しに使う一時ファイルの名前にフォルダを置き、書き込めなくする
        var blocker = Directory.CreateDirectory(new AppPaths(Path.Combine(_directory.Path, "data")).SettingsFile + ".tmp");
        viewModel.Columns.Value = 8;
        await WaitUntilAsync(() => viewModel.Message.Value.Length > 0);
        blocker.Delete();
        viewModel.TileSize.Value = TileSize.Large;
        var saved = await viewModel.FlushAsync();
        viewModel.Dispose();

        saved.Should().BeTrue();
        viewModel.Message.Value.Should().BeEmpty();
        _store.Current.Columns.Should().Be(8);
        _store.Current.TileSize.Should().Be(TileSize.Large);
    }

    /// <summary>自動更新を切ったことを保存できず、戻したときにまとめて保存しても、前に選んだ更新は取り消す。ほかの項目の保存では取り消さない。</summary>
    [Fact]
    public async Task 自動更新を切って戻したら選んだ更新を取り消す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        _store.Save(new AppSettings { ApprovedVersion = "1.3.0" });
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        viewModel.Columns.Value = 8;
        await viewModel.FlushAsync();
        _store.Current.ApprovedVersion.Should().Be("1.3.0");

        var blocker = Directory.CreateDirectory(new AppPaths(Path.Combine(_directory.Path, "data")).SettingsFile + ".tmp");
        viewModel.AutoUpdate.Value = false;
        await WaitUntilAsync(() => viewModel.Message.Value.Length > 0);
        blocker.Delete();
        viewModel.AutoUpdate.Value = true;
        var saved = await viewModel.FlushAsync();
        viewModel.Dispose();

        saved.Should().BeTrue();
        _store.Current.AutoUpdate.Should().BeTrue();
        _store.Current.ApprovedVersion.Should().BeNull();
    }

    /// <summary>書き込めないままなら、ほかの項目の保存を試みても、閉じるときに失敗を返す。</summary>
    [Fact]
    public async Task 保存できない変更が残っていれば失敗を返す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);
        var blocker = Directory.CreateDirectory(new AppPaths(Path.Combine(_directory.Path, "data")).SettingsFile + ".tmp");

        viewModel.Columns.Value = 8;
        viewModel.TileSize.Value = TileSize.Large;
        var saved = await viewModel.FlushAsync();
        viewModel.Dispose();
        blocker.Delete();

        saved.Should().BeFalse();
        viewModel.Message.Value.Should().Be(SettingsViewModel.SaveFailedMessage);
    }

    /// <summary>ウィンドウを開いている間にファイルで外したフォルダは、ウィンドウでほかのフォルダを追加しても書き戻さない。</summary>
    [Fact]
    public async Task ファイルで外したフォルダを書き戻さない()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var first = Path.Combine(_directory.Path, "First");
        var second = Path.Combine(_directory.Path, "Second");
        _store.Save(_store.Current with { IndexFolders = [first] });
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        // ウィンドウを開いた後に、利用者がファイルからフォルダを外したとする
        _store.Save(_store.Current with { IndexFolders = [] });
        _picker.Next = second;
        viewModel.AddFolderCommand.Execute(Unit.Default);
        await viewModel.FlushAsync();
        viewModel.Dispose();

        _store.Current.IndexFolders.Should().Equal(second);
    }

    /// <summary>大文字と小文字だけが違うフォルダは、表示の一覧からもまとめて外す。</summary>
    [Fact]
    public async Task 大文字と小文字だけが違うフォルダはまとめて外す()
    {
        SynchronizationContext.SetSynchronizationContext(new StashLaunch.Tests.Features.StashBoard.SerialSynchronizationContext());
        await Task.Yield();
        var folder = Path.Combine(_directory.Path, "Docs");
        _store.Save(_store.Current with { IndexFolders = [folder, folder.ToUpperInvariant()] });
        var viewModel = new SettingsViewModel(Mediator, _picker, _fallback);

        viewModel.RemoveFolderCommand.Execute(folder);
        await viewModel.FlushAsync();
        viewModel.Dispose();

        viewModel.IndexFolders.Should().BeEmpty();
        _store.Current.IndexFolders.Should().BeEmpty();
    }

    /// <summary>設定画面を開く要求で、ウィンドウを開く。</summary>
    [Fact]
    public async Task OpenSettings_ウィンドウを開く()
    {
        await Mediator.SendAsync(new OpenSettingsCommand());

        _window.ShowCount.Should().Be(1);
        _launcher.CloseCount.Should().Be(1);
    }

    /// <summary>
    /// サービスとフォルダを片付ける。
    /// </summary>
    public void Dispose()
    {
        _services.Dispose();
        _store.Dispose();
        _fallback.Dispose();
        _directory.Dispose();
    }

    /// <summary>
    /// 条件が満たされるまで待つ。5秒で打ち切る。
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
    /// 選んだことにするフォルダを返す偽物。
    /// </summary>
    private sealed class FakeFolderPicker : IFolderPicker
    {
        /// <summary>次に返すフォルダ。<see langword="null"/> なら選ばなかったことにする。</summary>
        public string? Next { get; set; }

        /// <summary>
        /// 決めておいたフォルダを返す。
        /// </summary>
        /// <returns>決めておいたフォルダ。</returns>
        public string? Pick() => Next;
    }

    /// <summary>
    /// ランチャーを隠した回数を数える偽物。
    /// </summary>
    private sealed class FakeLauncherWindow : ILauncherWindow
    {
        /// <summary>出しているかどうか。</summary>
        public bool IsOpen { get; private set; }

        /// <summary>隠した回数。</summary>
        public int CloseCount { get; private set; }

        /// <summary>
        /// 出したことにする。
        /// </summary>
        /// <param name="method">呼び出した方法。</param>
        public void Open(SummonMethod method = SummonMethod.Direct) => IsOpen = true;

        /// <summary>
        /// 隠した回数を数える。
        /// </summary>
        public void Close()
        {
            IsOpen = false;
            CloseCount++;
        }
    }

    /// <summary>
    /// ウィンドウを開いた回数を数える偽物。
    /// </summary>
    private sealed class FakeSettingsWindow : ISettingsWindow
    {
        /// <summary>ウィンドウを開いた回数。</summary>
        public int ShowCount { get; private set; }

        /// <summary>
        /// 開いた回数を数える。
        /// </summary>
        public void Show() => ShowCount++;
    }
}
