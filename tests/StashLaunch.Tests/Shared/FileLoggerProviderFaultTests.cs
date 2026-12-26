using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Logging;
using System.IO;

namespace StashLaunch.Tests.Shared;

/// <summary>
/// <see cref="FileLoggerProvider"/> の、日付の切り替え、書けない状態からの回復、同時の書き込みのテスト。
/// </summary>
public sealed class FileLoggerProviderFaultTests : IDisposable
{
    /// <summary>ログを置くフォルダ。</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>テストが進める時計。</summary>
    private readonly MovableTime _time = new();

    /// <summary>日付が変わったらファイルを替え、時計が戻っても前の内容を消さない。</summary>
    [Fact]
    public void 日付に合わせてファイルを替え前の内容を残す()
    {
        using (var provider = new FileLoggerProvider(_directory.Path, _time))
        {
            var logger = provider.CreateLogger("分類");
            foreach (var (at, text) in new[] { ("2026-12-21T23:59:59.999Z", "A"), ("2026-12-22T00:00:00Z", "B"), ("2026-12-21T12:00:00Z", "C"), ("2026-12-22T01:00:00Z", "D") })
            {
                _time.Now = DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture);
                logger.LogInformation("{Text}", text);
            }
        }

        MessagesOf("20261221").Should().Equal("A", "C");
        MessagesOf("20261222").Should().Equal("B", "D");
    }

    /// <summary>書けなかった後でも、書けるようになったら続きを書く。</summary>
    [Fact]
    public void 書けるようになったら続きを書く()
    {
        var logs = Path.Combine(_directory.Path, "logs");
        File.WriteAllText(logs, string.Empty);
        using (var provider = new FileLoggerProvider(logs, _time))
        {
            provider.CreateLogger("分類").LogInformation("捨てる");
            File.Delete(logs);
            provider.CreateLogger("分類").LogInformation("残す");
        }

        MessagesOf("20261221", logs).Should().Equal("残す");
    }

    /// <summary>古いログを消せなくても、今日のログは書く。</summary>
    [Fact]
    public void 古いログを消せなくても書く()
    {
        var old = Path.Combine(_directory.Path, "stashlaunch-20261201.log");
        using (new FileStream(old, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var provider = new FileLoggerProvider(_directory.Path, _time))
            provider.CreateLogger("分類").LogInformation("開始");

        MessagesOf("20261221").Should().Equal("開始");
        File.Exists(old).Should().BeTrue();
    }

    /// <summary>複数のスレッドから同時に書いても、行が欠けたり混ざったりしない。書いたものは、閉じる前から読める。</summary>
    [Fact]
    public void 同時に書いても行が混ざらない()
    {
        using var provider = new FileLoggerProvider(_directory.Path, _time);

        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, thread =>
        {
            var logger = provider.CreateLogger($"分類{thread}");
            for (var i = 0; i < 500; i++)
                logger.LogInformation("{Thread}-{Number}", thread, i);
        });

        var expected = Enumerable.Range(0, 8).SelectMany(thread => Enumerable.Range(0, 500).Select(i => $"{thread}-{i}"));
        MessagesOf("20261221").Order(StringComparer.Ordinal).Should().Equal(expected.Order(StringComparer.Ordinal));
    }

    /// <summary>2 回破棄しても例外を出さず、ファイルを握ったままにしない。</summary>
    [Fact]
    public void Dispose_ファイルを握ったままにしない()
    {
        var provider = new FileLoggerProvider(_directory.Path, _time);
        provider.CreateLogger("分類").LogInformation("開始");

        provider.Dispose();
        provider.Dispose();

        using var exclusive = new FileStream(Path.Combine(_directory.Path, "stashlaunch-20261221.log"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        exclusive.Length.Should().BePositive();
    }

    /// <summary>
    /// 一時フォルダを消す。
    /// </summary>
    public void Dispose() => _directory.Dispose();

    /// <summary>
    /// ログの本文を、書いた順に読む。
    /// </summary>
    /// <param name="date">日付。</param>
    /// <param name="directory">フォルダ。省くと一時フォルダ。</param>
    /// <returns>本文。</returns>
    private List<string> MessagesOf(string date, string? directory = null)
    {
        using var stream = new FileStream(Path.Combine(directory ?? _directory.Path, $"stashlaunch-{date}.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..])
            .ToList();
    }

    /// <summary>
    /// テストが時刻を決める時計。
    /// </summary>
    private sealed class MovableTime : TimeProvider
    {
        /// <summary>今の時刻。</summary>
        public DateTimeOffset Now { get; set; } = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

        /// <summary>地域の時刻を UTC にする。</summary>
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        /// <summary>
        /// 決めた時刻を返す。
        /// </summary>
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
