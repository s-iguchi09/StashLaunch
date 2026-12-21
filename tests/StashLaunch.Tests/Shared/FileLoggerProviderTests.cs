using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Logging;
using System.IO;

namespace StashLaunch.Tests.Shared;

/// <summary>
/// <see cref="FileLoggerProvider"/> のテスト。
/// </summary>
public class FileLoggerProviderTests
{
    /// <summary>本文と例外が、日付ごとのファイルに残る。</summary>
    [Fact]
    public void ログと例外を日付ごとのファイルに書く()
    {
        using var directory = new TemporaryDirectory();
        var logs = Path.Combine(directory.Path, "logs");
        using (var provider = new FileLoggerProvider(logs, new FixedTimeProvider(2026, 12, 21)))
        {
            provider.CreateLogger("分類").LogError(new InvalidOperationException("原因"), "失敗 {Count}", 3);
        }

        File.ReadAllText(Path.Combine(logs, "stashlaunch-20261221.log"))
            .Should().StartWith("2026/12/21 12:00:00.000 [Error] 分類: 失敗 3")
            .And.Contain("原因");
    }

    /// <summary>保存期間を過ぎたログだけを消す。</summary>
    [Fact]
    public void 保存期間を過ぎたログを消す()
    {
        using var directory = new TemporaryDirectory();
        foreach (var name in new[] { "stashlaunch-20261207.log", "stashlaunch-20261208.log", "stashlaunch-memo.log", "other.txt" })
            File.WriteAllText(Path.Combine(directory.Path, name), string.Empty);

        using (var provider = new FileLoggerProvider(directory.Path, new FixedTimeProvider(2026, 12, 21)))
        {
            provider.CreateLogger("分類").LogInformation("開始");
        }

        Directory.GetFiles(directory.Path).Select(Path.GetFileName).Should().BeEquivalentTo(
            "stashlaunch-20261208.log", "stashlaunch-20261221.log", "stashlaunch-memo.log", "other.txt");
    }

    /// <summary>書き込めない場所でも例外を出さない。</summary>
    [Fact]
    public void 書き込めなくても例外を出さない()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "file");
        File.WriteAllText(file, string.Empty);
        using var provider = new FileLoggerProvider(file, TimeProvider.System);

        var log = () => provider.CreateLogger("分類").LogInformation("開始");

        log.Should().NotThrow();
    }

    /// <summary>
    /// 指定した日の正午で止まった時計。
    /// </summary>
    /// <param name="year">年。</param>
    /// <param name="month">月。</param>
    /// <param name="day">日。</param>
    private sealed class FixedTimeProvider(int year, int month, int day) : TimeProvider
    {
        /// <summary>
        /// 地域の時刻を UTC にする。
        /// </summary>
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        /// <summary>
        /// 指定した日の正午（UTC）を返す。
        /// </summary>
        public override DateTimeOffset GetUtcNow() => new(year, month, day, 12, 0, 0, TimeSpan.Zero);
    }
}
