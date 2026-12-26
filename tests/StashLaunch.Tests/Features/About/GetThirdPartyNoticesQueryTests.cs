using StashLaunch.Features.About;
using System.IO;
using System.Text.Json;

namespace StashLaunch.Tests.Features.About;

/// <summary>
/// <see cref="GetThirdPartyNoticesQuery"/> のテスト。
/// </summary>
public sealed class GetThirdPartyNoticesQueryTests
{
    /// <summary>本体が使うライブラリは、間接に使うものも含めて、すべて一覧に載っている。</summary>
    [Fact]
    public async Task HandleAsync_本体が使うライブラリがすべて載っている()
    {
        var text = await new GetThirdPartyNoticesQueryHandler().HandleAsync(new(), CancellationToken.None);
        var listed = text.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("- ")).Select(line => line[2..]).ToList();

        // 本体の依存の一覧から、本体とテストのためのものを除いた、パッケージの名前を取る
        using var dependencies = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "StashLaunch.deps.json")));
        var used = dependencies.RootElement.GetProperty("libraries").EnumerateObject()
            .Select(library => library.Name.Split('/')[0].Replace("runtimepack.", string.Empty))
            .Where(name => name != "StashLaunch")
            .ToList();

        used.Should().Contain("R3");
        used.Where(name => !listed.Any(item => item.EndsWith('*') ? name.StartsWith(item[..^1]) : name == item)).Should().BeEmpty();
    }

    /// <summary>StashLaunch 自身のライセンスを、最初に出す。</summary>
    [Fact]
    public async Task HandleAsync_StashLaunch自身のライセンスが先頭にある()
    {
        var text = await new GetThirdPartyNoticesQueryHandler().HandleAsync(new(), CancellationToken.None);

        text.Should().StartWith("StashLaunch のライセンス").And.Contain("Copyright (c) 2026 s-iguchi09");
        text.IndexOf("s-iguchi09", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("Cysharp", StringComparison.Ordinal));
    }

    /// <summary>配布物に足す実行ファイルの部品の一覧は、今使っている vpk の版で作ったものである。</summary>
    [Fact]
    public async Task HandleAsync_実行ファイルの部品の一覧がvpkの版と合っている()
    {
        var text = await new GetThirdPartyNoticesQueryHandler().HandleAsync(new(), CancellationToken.None);

        using var tools = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "dotnet-tools.json")));
        var version = tools.RootElement.GetProperty("tools").GetProperty("vpk").GetProperty("version").GetString();

        text.Should().Contain($"vpk {version}（", "vpk の版を変えたら、installer/update-rust-notices.mjs で作り直す");
    }
}
