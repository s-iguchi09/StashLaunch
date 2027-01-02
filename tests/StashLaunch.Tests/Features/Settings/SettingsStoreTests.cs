using Microsoft.Extensions.Logging.Abstractions;
using R3;
using StashLaunch.Features.Settings;
using StashLaunch.Shared;
using System.IO;

namespace StashLaunch.Tests.Features.Settings;

/// <summary>
/// <see cref="SettingsStore"/> のテスト。
/// </summary>
public sealed class SettingsStoreTests : IDisposable
{
    /// <summary>設定を置くフォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>データの置き場所。</summary>
    private readonly AppPaths _paths;

    /// <summary>テストの対象。</summary>
    private readonly SettingsStore _store;

    /// <summary>
    /// 空のフォルダを置き場所にして初期化する。
    /// </summary>
    public SettingsStoreTests()
    {
        _paths = new(Path.Combine(_directory.Path, "data"));
        _store = new(_paths, NullLogger<SettingsStore>.Instance);
    }

    /// <summary>書き込めないときは例外で知らせ、今の設定もファイルも変えない。書けるようになれば保存できる。</summary>
    [Fact]
    public void Update_書き込めなければ何も変えない()
    {
        _store.Load();
        var before = File.ReadAllText(_paths.SettingsFile);
        var notified = 0;
        using var subscription = _store.Changed.Subscribe(_ => notified++);
        File.SetAttributes(_paths.SettingsFile, FileAttributes.ReadOnly);

        var update = () => _store.Update(settings => settings with { Columns = 9 });

        update.Should().Throw<UnauthorizedAccessException>();
        _store.Current.Columns.Should().Be(AppSettings.DefaultColumns);
        notified.Should().Be(0);
        File.ReadAllText(_paths.SettingsFile).Should().Be(before);

        File.SetAttributes(_paths.SettingsFile, FileAttributes.Normal);
        update();
        _store.Current.Columns.Should().Be(9);
        notified.Should().Be(1);
        Directory.GetFiles(_paths.DataDirectory).Should().Equal(_paths.SettingsFile);
    }

    /// <summary>ほかのアプリがファイルを握っている間の保存は失敗し、内容を失わない。</summary>
    [Fact]
    public void Update_ほかのアプリが使っている間は内容を失わない()
    {
        Write("{ \"columns\": 8 }");
        _store.Load();
        var update = () => _store.Update(settings => settings with { Rows = 5 });

        using (new FileStream(_paths.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None))
            update.Should().Throw<IOException>();
        File.ReadAllText(_paths.SettingsFile).Should().Be("{ \"columns\": 8 }");

        update();
        _store.Load();
        (_store.Current.Columns, _store.Current.Rows).Should().Be((8, 5));
    }

    /// <summary>複数のスレッドから同時に変えても、どの変更も失わない。</summary>
    [Fact]
    public void Update_同時に変えても失わない()
    {
        _store.Load();

        Parallel.For(0, 50, i => _store.Update(settings => settings with { IndexFolders = [.. settings.IndexFolders, $@"C:\{i}"] }));

        _store.Load();
        _store.Current.IndexFolders.Should().BeEquivalentTo(Enumerable.Range(0, 50).Select(i => $@"C:\{i}"));
    }

    /// <summary>ファイルがなければ既定値で作り、次からはそれを読む。</summary>
    [Fact]
    public void Load_ファイルがなければ既定値で作る()
    {
        _store.Load().Should().BeTrue();

        _store.Current.Should().BeEquivalentTo(new AppSettings());
        File.ReadAllText(_paths.SettingsFile).Should().Contain("\"showHotkey\": \"Alt+Shift+Space\"");
        _store.Load().Should().BeTrue();
        _store.Current.Should().BeEquivalentTo(new AppSettings());
    }

    /// <summary>読み終えるまでは、自動の更新を切っておく。</summary>
    [Fact]
    public void Current_読み込む前は自動の更新を切っておく()
    {
        _store.Current.AutoUpdate.Should().BeFalse();

        _store.Load();

        _store.Current.AutoUpdate.Should().BeTrue();
    }

    /// <summary>設定のファイルがあるかを確かめられないときは、ないものとして扱わず、自動の更新を切る。</summary>
    [Fact]
    public void Load_ファイルとして読めなければ自動の更新を切る()
    {
        Directory.CreateDirectory(_paths.SettingsFile);

        _store.Load().Should().BeFalse();

        _store.Current.AutoUpdate.Should().BeFalse();
        SettingsStore.ReadBeforeStart(_paths).Should().BeNull();
    }

    /// <summary>書かれた値を読み込む。コメント、末尾のカンマ、知らない項目があってもよい。</summary>
    [Fact]
    public void Load_書かれた値を読み込む()
    {
        Write("{ // メモ\n \"showHotkey\": \"Ctrl+Alt+S\", \"unknown\": 1, }");

        _store.Load().Should().BeTrue();

        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+S");
    }

    /// <summary>索引のフォルダの null と空の要素は除く。</summary>
    [Theory]
    [InlineData("{ \"indexFolders\": null }", new string[0])]
    [InlineData("{ \"indexFolders\": [null, \"\", \"C:\\\\a\"] }", new[] { @"C:\a" })]
    public void Load_索引のフォルダのnullを除く(string text, string[] expected)
    {
        Write(text);

        _store.Load().Should().BeTrue();

        _store.Current.IndexFolders.Should().Equal(expected);
    }

    /// <summary>壊れたファイルでは、別の設定を変えて保存しても、自動の更新を勝手にオンに戻さない。</summary>
    [Fact]
    public void Update_壊れた後の保存で自動の更新をオンに戻さない()
    {
        Write("{ \"autoUpdate\": false, 壊れた設定");
        _store.Load();

        _store.Update(settings => settings with { });

        _store.Current.AutoUpdate.Should().BeFalse();
        SettingsStore.ReadBeforeStart(_paths)!.AutoUpdate.Should().BeFalse();
    }

    /// <summary>壊れたファイルでは既定値になり、ファイルはそのまま残る。</summary>
    [Theory]
    [InlineData("")]
    [InlineData("{ \"showHotkey\": ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ \"showHotkey\": 5 }")]
    public void Load_壊れていれば既定値にしてファイルを残す(string text)
    {
        Write(text);

        _store.Load().Should().BeFalse();

        _store.Current.Should().BeEquivalentTo(new AppSettings { AutoUpdate = false });
        File.ReadAllText(_paths.SettingsFile).Should().Be(text);
    }

    /// <summary>読み込めなかったファイルは、初めて上書きする前に別の名前で残す。2回目の保存では残さない。</summary>
    [Fact]
    public void Save_読み込めなかったファイルを上書きする前に残す()
    {
        const string text = "{ \"showHotkey\": ";
        Write(text);
        _store.Load().Should().BeFalse();

        _store.Save(new AppSettings { ShowHotkey = "Ctrl+Alt+K" });
        _store.Save(new AppSettings { ShowHotkey = "Ctrl+Alt+L" });

        var backups = Directory.GetFiles(_paths.DataDirectory, "settings.json.broken-*");
        backups.Should().ContainSingle();
        File.ReadAllText(backups[0]).Should().Be(text);
        File.ReadAllText(_paths.SettingsFile).Should().Contain("Ctrl+Alt+L");
    }

    /// <summary>同じ秒に読み込めないことが続いても、前に残したファイルを上書きしない。</summary>
    [Fact]
    public void Save_前に残したファイルを上書きしない()
    {
        Write("{ \"showHotkey\": 1");
        _store.Load();
        _store.Save(new AppSettings());
        Write("{ \"showHotkey\": 2");
        _store.Load();
        _store.Save(new AppSettings());

        var contents = Directory.GetFiles(_paths.DataDirectory, "settings.json.broken-*").Select(File.ReadAllText);
        contents.Should().BeEquivalentTo(["{ \"showHotkey\": 1", "{ \"showHotkey\": 2"]);
    }

    /// <summary>一部を変える保存では、常駐している間に手で書き換えた項目を残し、その違いも知らせる。</summary>
    [Fact]
    public void Update_手で書き換えた項目を残す()
    {
        _store.Load();
        var received = new List<AppSettings>();
        using var subscription = _store.Changed.Subscribe(s => received.Add(s));
        Write("{ \"indexFolders\": [\"D:\\\\Tools\"] }");

        _store.Update(settings => settings with { ShowHotkey = "Ctrl+Alt+K" });

        _store.Current.IndexFolders.Should().Equal(@"D:\Tools");
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+K");
        received.Should().ContainSingle();
        File.ReadAllText(_paths.SettingsFile).Should().Contain("Tools");
    }

    /// <summary>起動時に読めなかったファイルを利用者が直していたら、直した中身を元に保存し、原本の控えも残す。</summary>
    [Fact]
    public void Update_直したファイルの項目を残す()
    {
        Write("{ \"showHotkey\": ");
        _store.Load().Should().BeFalse();
        Write("{ \"columns\": 9 }");

        _store.Update(settings => settings with { ShowHotkey = "Ctrl+Alt+K" });

        _store.Current.Columns.Should().Be(9);
        _store.Current.ShowHotkey.Should().Be("Ctrl+Alt+K");
        Directory.GetFiles(_paths.DataDirectory, "settings.json.broken-*").Should().ContainSingle();
    }

    /// <summary>中身が同じなら、一覧を作り直しただけでは変わったと知らせない。</summary>
    [Fact]
    public void Save_中身が同じなら知らせない()
    {
        _store.Load();
        var received = new List<AppSettings>();
        using var subscription = _store.Changed.Subscribe(s => received.Add(s));

        _store.Save(_store.Current with { IndexFolders = _store.Current.IndexFolders.ToList() });

        received.Should().BeEmpty();
    }

    /// <summary>null と書かれた項目は既定値になる。</summary>
    [Fact]
    public void Load_nullの項目は既定値にする()
    {
        Write("{ \"showHotkey\": null, \"stashHotkey\": null }");

        _store.Load().Should().BeTrue();

        _store.Current.ShowHotkey.Should().Be(AppSettings.DefaultShowHotkey);
        _store.Current.StashHotkey.Should().Be(AppSettings.DefaultStashHotkey);
    }

    /// <summary>レイアウトの項目を読み込む。列数と行数は範囲に収める。</summary>
    [Theory]
    [InlineData(0, 0, AppSettings.MinColumns, AppSettings.MinRows)]
    [InlineData(99, 99, AppSettings.MaxColumns, AppSettings.MaxRows)]
    [InlineData(7, 4, 7, 4)]
    public void Load_列数と行数を範囲に収める(int columns, int rows, int expectedColumns, int expectedRows)
    {
        Write($"{{ \"columns\": {columns}, \"rows\": {rows}, \"layout\": \"list\", \"tileSize\": \"large\", \"showLabels\": false }}");

        _store.Load().Should().BeTrue();

        _store.Current.Columns.Should().Be(expectedColumns);
        _store.Current.Rows.Should().Be(expectedRows);
        _store.Current.Layout.Should().Be(BoardLayout.List);
        _store.Current.TileSize.Should().Be(TileSize.Large);
        _store.Current.ShowLabels.Should().BeFalse();
    }

    /// <summary>知らない名前や数値が書かれた列挙の項目だけ既定値にし、ほかの項目は読む。</summary>
    [Theory]
    [InlineData("\"huge\"")]
    [InlineData("2")]
    [InlineData("\"2\"")]
    [InlineData("null")]
    public void Load_読めない列挙はその項目だけ既定値にする(string tileSize)
    {
        Write($"{{ \"tileSize\": {tileSize}, \"windowPosition\": \"nearCursor\", \"columns\": 8 }}");

        _store.Load().Should().BeTrue();

        _store.Current.TileSize.Should().Be(TileSize.Medium);
        _store.Current.WindowPosition.Should().Be(WindowPosition.NearCursor);
        _store.Current.Columns.Should().Be(8);
    }

    /// <summary>ウィンドウを開く隅と端は、読めない値と重なりを除く。書かれていないか null なら、使わない設定の左上の隅にする。</summary>
    [Theory]
    [InlineData("{}", new[] { ScreenPlace.TopLeft })]
    [InlineData("{ \"summonPlaces\": null }", new[] { ScreenPlace.TopLeft })]
    [InlineData("{ \"summonPlaces\": [] }", new ScreenPlace[0])]
    [InlineData("{ \"summonPlaces\": [\"right\", \"foo\", \"topLeft\", 3, \"RIGHT\"] }", new[] { ScreenPlace.TopLeft, ScreenPlace.Right })]
    public void Load_ウィンドウを開く隅と端を読む(string json, ScreenPlace[] expected)
    {
        Write(json);

        _store.Load().Should().BeTrue();

        _store.Current.SummonByMouse.Should().BeFalse();
        _store.Current.SummonPlaces.Should().Equal(expected);
    }

    /// <summary>保存した設定は次の読み込みで同じになり、変わったことを知らせる。同じ設定なら知らせない。</summary>
    [Fact]
    public void Save_保存して読み直すと同じになり_変わったことを知らせる()
    {
        _store.Load();
        var received = new List<AppSettings>();
        using var subscription = _store.Changed.Subscribe(s => received.Add(s));
        var settings = _store.Current with { Columns = 9, InitialTab = InitialTab.LastOpened, AutoHide = false };

        _store.Save(settings);
        _store.Save(settings);

        received.Should().Equal(settings);
        File.Exists(_paths.SettingsFile + ".tmp").Should().BeFalse();
        File.ReadAllText(_paths.SettingsFile).Should().Contain("\"initialTab\": \"lastOpened\"");
        var reloaded = new SettingsStore(_paths, NullLogger<SettingsStore>.Instance);
        reloaded.Load().Should().BeTrue();
        reloaded.Current.Should().BeEquivalentTo(settings);
    }

    /// <summary>
    /// 設定ファイルを書く。
    /// </summary>
    /// <param name="text">中身。</param>
    private void Write(string text)
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        File.WriteAllText(_paths.SettingsFile, text);
    }

    /// <summary>
    /// フォルダを消す。
    /// </summary>
    public void Dispose() => _directory.Dispose();
}
