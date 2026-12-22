using Microsoft.Extensions.Logging.Abstractions;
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

    /// <summary>ファイルが無ければ既定値で作り、次からはそれを読む。</summary>
    [Fact]
    public void Load_ファイルが無ければ既定値で作る()
    {
        _store.Load().Should().BeTrue();

        _store.Current.Should().BeEquivalentTo(new AppSettings());
        File.ReadAllText(_paths.SettingsFile).Should().Contain("\"showHotkey\": \"Alt+Shift+Space\"");
        _store.Load().Should().BeTrue();
        _store.Current.Should().BeEquivalentTo(new AppSettings());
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

        _store.Current.Should().BeEquivalentTo(new AppSettings());
        File.ReadAllText(_paths.SettingsFile).Should().Be(text);
    }

    /// <summary>null と書かれた項目は既定値になる。</summary>
    [Fact]
    public void Load_nullの項目は既定値にする()
    {
        Write("{ \"showHotkey\": null }");

        _store.Load().Should().BeTrue();

        _store.Current.ShowHotkey.Should().Be(AppSettings.DefaultShowHotkey);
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
