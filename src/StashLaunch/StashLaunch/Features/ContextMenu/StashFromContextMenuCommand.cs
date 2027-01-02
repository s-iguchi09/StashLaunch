using System.IO;
using StashLaunch.Features.StashBoard;
using StashLaunch.Features.Tabs;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 右クリックメニューで選んだファイルやフォルダを、Stash の末尾に登録する要求。
/// すでに登録されているものは動かさない(グリッドで決めた並びを、右クリックで崩さないため)。
/// </summary>
/// <param name="TabId">登録先のタブの ID。</param>
/// <param name="Paths">選んだ項目のパス。</param>
public sealed record StashFromContextMenuCommand(long TabId, IReadOnlyList<string> Paths) : ICommand<ContextMenuStashResult>;

/// <summary>
/// 右クリックメニューからの登録の結果。
/// </summary>
/// <param name="Added">新しく登録した項目の表示名。</param>
/// <param name="Existing">すでに登録されていた項目の表示名。</param>
/// <param name="Skipped">見つからないなど、登録できなかったパスの数。</param>
/// <param name="Tab">登録先のタブ。右クリックメニューを出した後に削除されたなど、タブがなければ <see langword="null"/>。</param>
public sealed record ContextMenuStashResult(IReadOnlyList<string> Added, IReadOnlyList<string> Existing, int Skipped, StashTab? Tab);

/// <summary>
/// <see cref="StashFromContextMenuCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
public sealed class StashFromContextMenuCommandHandler(StashDatabase database, TimeProvider time)
    : ICommandHandler<StashFromContextMenuCommand, ContextMenuStashResult>
{
    /// <summary>
    /// 登録できるパスを、末尾に順に置く。
    /// </summary>
    /// <returns>登録の結果。</returns>
    public ValueTask<ContextMenuStashResult> HandleAsync(StashFromContextMenuCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Stash(command), cancellationToken));

    /// <summary>
    /// 登録できるパスを、末尾に順に置く。別のスレッドで動く。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <returns>登録の結果。</returns>
    private ContextMenuStashResult Stash(StashFromContextMenuCommand command)
    {
        // 種類を決めるにはファイルシステムを見る(ネットワークの場所なら遅い)ので、データベースを書き込みで握る前に済ませる。
        // 右クリックで送られるのは、今あるファイルとフォルダのパスだけ。URL と、見つからないものは受け付けない。
        // 見つからないもの(一時的に届かないネットワークの場所など)を登録すると、フォルダをファイルと取り違えることがあるため
        var paths = command.Paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var targets = new List<(string Target, StashItemKind Kind, string Name)>();
        foreach (var path in paths)
        {
            if (StashTarget.TryClassify(path, out var kind, out var name)
                && (kind == StashItemKind.Folder || (kind == StashItemKind.File && File.Exists(path))))
                targets.Add((path, kind, name));
        }

        var skipped = paths.Count - targets.Count;
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var tab = TabRows.LoadAll(connection, transaction).FirstOrDefault(tab => tab.Id == command.TabId);
        if (tab is null)
            return new([], [], skipped, null);

        var items = StashItemRows.LoadTab(connection, transaction, command.TabId);
        var added = new List<string>();
        var existing = new List<string>();

        foreach (var (target, kind, name) in targets)
        {
            var found = items.FirstOrDefault(item => StashTarget.IsSame(item.Kind, item.Target, kind, target));
            if (found is not null)
            {
                existing.Add(found.DisplayName);
                continue;
            }

            var item = new StashItem(0, command.TabId, kind, target, name, items.Count);
            var id = StashItemRows.Insert(connection, transaction, item, time.GetUtcNow());
            items.Add(item with { Id = id });
            added.Add(name);
        }

        if (added.Count > 0)
        {
            StashItemRows.WriteOrder(connection, transaction, items.Select(item => item.Id).ToList());
            transaction.Commit();
        }

        return new(added, existing, skipped, tab);
    }
}
