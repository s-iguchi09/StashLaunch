using Microsoft.Extensions.Logging;
using R3;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared;
using StashLaunch.Shared.Mediator;
using StashLaunch.ShellExtension;
using System.IO;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューに並べるタブの一覧を、ファイルに書く要求。
/// </summary>
/// <param name="Tabs">利用者のタブ。並び順。</param>
public sealed record WriteContextMenuTabsCommand(IReadOnlyList<StashTab> Tabs) : ICommand<Unit>;

/// <summary>
/// <see cref="WriteContextMenuTabsCommand"/> を処理する。
/// </summary>
/// <param name="paths">データの置き場所。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class WriteContextMenuTabsCommandHandler(AppPaths paths, ILogger<WriteContextMenuTabsCommandHandler> logger)
    : ICommandHandler<WriteContextMenuTabsCommand, Unit>
{
    /// <summary>
    /// 内容が変わっていれば書く。書けなくても、次に一覧を読み込んだときにまた書くので、ログに残すだけにする。
    /// </summary>
    /// <returns>書き終えたら完了するタスク。</returns>
    public async ValueTask<Unit> HandleAsync(WriteContextMenuTabsCommand command, CancellationToken cancellationToken)
    {
        await Task.Run(() => Write(command.Tabs), cancellationToken);
        return Unit.Default;
    }

    /// <summary>
    /// 内容が変わっていれば書く。別のスレッドで動く。
    /// </summary>
    /// <param name="tabs">利用者のタブ。</param>
    private void Write(IReadOnlyList<StashTab> tabs)
    {
        var file = Path.Combine(paths.DataDirectory, TabListFile.FileName);
        var text = TabListFile.Format(tabs.Select(tab => new TabEntry(tab.Id, tab.Name)));
        try
        {
            if (File.Exists(file) && File.ReadAllText(file) == text)
                return;

            // 途中まで書いたものを右クリックメニューに読まれないよう、別の名前で書いてから置き換える
            Directory.CreateDirectory(paths.DataDirectory);
            var temporary = file + ".tmp";
            File.WriteAllText(temporary, text);
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("右クリックメニューに並べるタブの一覧を書けませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
        }
    }
}
