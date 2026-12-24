using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 項目のメモを書き換える。縦型のリストで、名前の下に出す。
/// </summary>
/// <param name="ItemId">項目の ID。</param>
/// <param name="Memo">メモ。前後の空白は除く。空ならメモを消す。</param>
public sealed record SetItemMemoCommand(long ItemId, string Memo) : ICommand<bool>;

/// <summary>
/// <see cref="SetItemMemoCommand"/> を処理する。
/// </summary>
/// <param name="database">データベース。</param>
public sealed class SetItemMemoCommandHandler(StashDatabase database) : ICommandHandler<SetItemMemoCommand, bool>
{
    /// <summary>メモの長さの上限。</summary>
    public const int MaxLength = 200;

    /// <summary>
    /// メモを書き換える。データベースを使うので、別のスレッドで行う。
    /// </summary>
    /// <param name="command">要求。</param>
    /// <param name="cancellationToken">中断の通知。</param>
    /// <returns>書き換えたら <see langword="true"/>。項目が無ければ <see langword="false"/>。</returns>
    public ValueTask<bool> HandleAsync(SetItemMemoCommand command, CancellationToken cancellationToken) =>
        new(Task.Run(() => Write(command.ItemId, Normalize(command.Memo)), cancellationToken));

    /// <summary>
    /// メモの前後の空白を除き、改行を空白にして、長さを上限に収める。絵文字などのサロゲートペアの途中では切らない。
    /// </summary>
    /// <param name="memo">メモ。</param>
    /// <returns>そろえたメモ。</returns>
    public static string Normalize(string memo)
    {
        var text = memo.ReplaceLineEndings(" ").Trim();
        if (text.Length <= MaxLength)
            return text;

        var length = char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return text[..length].TrimEnd();
    }

    /// <summary>
    /// メモをデータベースに書く。
    /// </summary>
    /// <param name="itemId">項目の ID。</param>
    /// <param name="memo">メモ。</param>
    /// <returns>書き換えたら <see langword="true"/>。</returns>
    private bool Write(long itemId, string memo)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE items SET memo = $memo WHERE id = $id;";
        command.Parameters.AddWithValue("$memo", memo);
        command.Parameters.AddWithValue("$id", itemId);
        return command.ExecuteNonQuery() > 0;
    }
}
