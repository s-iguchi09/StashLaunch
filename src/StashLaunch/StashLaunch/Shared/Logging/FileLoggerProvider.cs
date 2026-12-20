using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;

namespace StashLaunch.Shared.Logging;

/// <summary>
/// ログを1日1ファイルで書き出す <see cref="ILoggerProvider"/>。
/// 異常終了の直前まで残るよう、1件ごとに書き込む。
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    /// <summary>ログを残す日数。</summary>
    internal const int RetentionDays = 14;

    /// <summary>ログファイル名の先頭。</summary>
    private const string FilePrefix = "stashlaunch-";

    /// <summary>分類名ごとのロガー。</summary>
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();

    /// <summary>書き込みの排他に使うロック。</summary>
    private readonly Lock _lock = new();

    /// <summary>ログを置くフォルダ。</summary>
    private readonly string _directory;

    /// <summary>現在時刻の取得元。</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>今日のログファイル。まだ開いていないときは <see langword="null"/>。</summary>
    private StreamWriter? _writer;

    /// <summary><see cref="_writer"/> が受け持つ日付。</summary>
    private DateOnly _writerDate;

    /// <summary>
    /// 書き出し先を指定して初期化する。
    /// </summary>
    /// <param name="directory">ログを置くフォルダ。</param>
    /// <param name="timeProvider">現在時刻の取得元。</param>
    public FileLoggerProvider(string directory, TimeProvider timeProvider)
    {
        _directory = directory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// 分類ごとのロガーを作る。
    /// </summary>
    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(this, name));

    /// <summary>
    /// 1件のログを書き込む。書き込めなくても本体の動作は止めない。
    /// </summary>
    /// <param name="level">重要度。</param>
    /// <param name="category">分類名。</param>
    /// <param name="message">本文。</param>
    /// <param name="exception">一緒に記録する例外。</param>
    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        var now = _timeProvider.GetLocalNow();
        var line = new StringBuilder()
            .Append(now.ToString("yyyy/MM/dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(" [").Append(level).Append("] ")
            .Append(category).Append(": ").Append(message);
        if (exception is not null)
            line.AppendLine().Append(exception);

        lock (_lock)
        {
            try
            {
                GetWriter(DateOnly.FromDateTime(now.DateTime)).WriteLine(line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // ログの保存先が使えないだけなら、ランチャーとしては動き続ける
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }

    /// <summary>
    /// 指定した日のログファイルを開く。日付が変わったら切り替え、古いファイルを消す。
    /// </summary>
    /// <param name="date">日付。</param>
    /// <returns>書き込み先。</returns>
    private StreamWriter GetWriter(DateOnly date)
    {
        if (_writer is not null && _writerDate == date)
            return _writer;

        // 閉じるのに失敗しても、閉じたはずの書き込み先を使い続けないよう、先に手放す
        var previous = _writer;
        _writer = null;
        previous?.Dispose();

        Directory.CreateDirectory(_directory);
        DeleteOldFiles(date);

        var path = Path.Combine(_directory, $"{FilePrefix}{date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
        _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            AutoFlush = true,
        };
        _writerDate = date;
        return _writer;
    }

    /// <summary>
    /// 保存期間を過ぎたログファイルを消す。
    /// </summary>
    /// <param name="today">今日の日付。</param>
    private void DeleteOldFiles(DateOnly today)
    {
        foreach (var path in Directory.EnumerateFiles(_directory, $"{FilePrefix}*.log"))
        {
            var text = Path.GetFileNameWithoutExtension(path)[FilePrefix.Length..];
            if (!DateOnly.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || date > today.AddDays(-RetentionDays))
                continue;

            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 消せない古いログは次の機会に消す
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }

    /// <summary>
    /// 開いているログファイルを閉じる。
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            var writer = _writer;
            _writer = null;
            try
            {
                writer?.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // ディスクが一杯などで書き出せなくても、終了処理は止めない
            }
        }
    }

    /// <summary>
    /// 分類名を添えて <see cref="FileLoggerProvider"/> へ書き込むロガー。
    /// </summary>
    /// <param name="provider">書き込み先。</param>
    /// <param name="category">分類名。</param>
    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        /// <summary>
        /// スコープを始める。スコープは記録しない。
        /// </summary>
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <summary>
        /// 指定の細かさで記録するかを返す。
        /// </summary>
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        /// <summary>
        /// ログを1件書き込む。
        /// </summary>
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                provider.Write(logLevel, category, formatter(state, exception), exception);
        }
    }
}
