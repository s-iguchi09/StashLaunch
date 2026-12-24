using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using StashLaunch.ShellExtension;
using System.IO;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューに並べるタブの一覧を読み、ファイルに書く要求。同時に 2 つ送らない。
/// </summary>
public sealed record WriteContextMenuTabsCommand : ICommand<Unit>;

/// <summary>
/// <see cref="WriteContextMenuTabsCommand"/> を処理する。
/// </summary>
/// <param name="paths">データの置き場所。</param>
/// <param name="database">データベース。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class WriteContextMenuTabsCommandHandler(AppPaths paths, StashDatabase database, ILogger<WriteContextMenuTabsCommandHandler> logger)
    : ICommandHandler<WriteContextMenuTabsCommand, Unit>
{
    /// <summary>置き換えを試す回数。</summary>
    private const int MaxAttempts = 10;

    /// <summary>置き換えられなかったとき、もう一度試すまで待つ長さ。</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(20);

    /// <summary>
    /// 内容が変わっていれば書く。書けなくても、次に一覧が変わったときにまた書くので、ログに残すだけにする。
    /// </summary>
    /// <returns>書き終えたら完了するタスク。</returns>
    public async ValueTask<Unit> HandleAsync(WriteContextMenuTabsCommand command, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(() => WriteAsync(cancellationToken), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            logger.LogWarning("右クリックメニューに並べるタブの一覧を書けませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
        }

        return Unit.Default;
    }

    /// <summary>
    /// 今のタブの一覧を読み、内容が変わっていれば書く。別のスレッドで動く。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>書き終えたら完了するタスク。</returns>
    private async Task WriteAsync(CancellationToken cancellationToken)
    {
        string text;
        using (var connection = database.Open())
            text = TabListFile.Format(TabRows.LoadAll(connection, null).Select(tab => new TabEntry(tab.Id, tab.Name)));

        var file = Path.Combine(paths.DataDirectory, TabListFile.FileName);
        if (File.Exists(file) && File.ReadAllText(file) == text)
            return;

        // 途中まで書いたものを右クリックメニューに読まれないよう、別の名前で書いてから置き換える
        var temporary = file + ".tmp";
        File.WriteAllText(temporary, text);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, file, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && ex is (IOException or UnauthorizedAccessException))
            {
                // 右クリックメニューがちょうど読んでいる間は置き換えられない。読むのはすぐ終わるので、少し待って試し直す
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }
}
