using Microsoft.Extensions.Logging.Abstractions;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared;
using System.IO;

namespace StashLaunch.Tests.Features.StashBoard;

/// <summary>
/// <see cref="IconCache"/> のテスト。本物のシェルから、一時フォルダのファイルのアイコンを取り出す。
/// </summary>
public sealed class IconCacheTests : IDisposable
{
    /// <summary>一時フォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>データの置き場所。</summary>
    private readonly AppPaths _paths;

    /// <summary>
    /// 一時フォルダをデータの置き場所にする。
    /// </summary>
    public IconCacheTests() => _paths = new(Path.Combine(_directory.Path, "data"));

    /// <summary>取り出したアイコンを保存し、同時に頼まれても 1 回だけ取り出す。元のファイルが消えても、保存したものを返す。</summary>
    [Fact]
    public async Task GetAsync_一度だけ取り出して保存する()
    {
        var item = CreateItem("a.txt");
        using (var cache = Create())
        {
            var icons = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => cache.GetAsync(item)));
            icons[0].Should().NotBeNull();
            icons.Distinct().Should().ContainSingle();
        }

        Directory.GetFiles(_paths.IconCacheDirectory).Should().ContainSingle().Which.Should().EndWith(".png");
        File.Delete(item.Target);
        using var restarted = Create();
        (await restarted.GetAsync(item)).Should().NotBeNull();
    }

    /// <summary>保存したアイコンが壊れていたら、取り出し直して保存し直す。</summary>
    /// <param name="length">残す先頭のバイト数。</param>
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task GetAsync_壊れたキャッシュを作り直す(int length)
    {
        var item = CreateItem("a.txt");
        using (var cache = Create())
            await cache.GetAsync(item);
        var file = Directory.GetFiles(_paths.IconCacheDirectory).Single();
        var original = File.ReadAllBytes(file);
        File.WriteAllBytes(file, original[..length]);

        using var restarted = Create();
        (await restarted.GetAsync(item)).Should().NotBeNull();

        File.ReadAllBytes(file).Should().Equal(original);
    }

    /// <summary>取り出せなかったことは覚えず、対象ができたら取り出す。</summary>
    [Fact]
    public async Task GetAsync_失敗を覚えない()
    {
        var item = CreateItem("a.txt");
        File.Delete(item.Target);
        using var cache = Create();

        var missing = await cache.GetAsync(item);
        File.WriteAllText(item.Target, string.Empty);
        await Task.Delay(50);

        missing.Should().BeNull();
        (await cache.GetAsync(item)).Should().NotBeNull();
    }

    /// <summary>保存できなくてもアイコンは返し、破棄の後は例外を投げずに取り消す。</summary>
    [Fact]
    public async Task GetAsync_保存できなくても返す()
    {
        Directory.CreateDirectory(_paths.DataDirectory);
        File.WriteAllText(_paths.IconCacheDirectory, string.Empty);
        using var cache = Create();

        (await cache.GetAsync(CreateItem("a.txt"))).Should().NotBeNull();
        cache.Dispose();

        cache.GetAsync(CreateItem("b.txt")).IsCanceled.Should().BeTrue();
    }

    /// <summary>
    /// 一時フォルダを消す。
    /// </summary>
    public void Dispose() => _directory.Dispose();

    /// <summary>
    /// 一時フォルダに保存するキャッシュを作る。
    /// </summary>
    /// <returns>キャッシュ。</returns>
    private IconCache Create() => new(_paths, NullLogger<IconCache>.Instance);

    /// <summary>
    /// ファイルを作り、その項目を返す。
    /// </summary>
    /// <param name="name">ファイル名。</param>
    /// <returns>項目。</returns>
    private StashItem CreateItem(string name)
    {
        var path = Path.Combine(_directory.Path, name);
        File.WriteAllText(path, string.Empty);
        return new(1, 1, StashItemKind.File, path, name, 0);
    }
}
