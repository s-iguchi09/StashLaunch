using Microsoft.Extensions.Logging;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared.Mediator;
using StashLaunch.Shared.Persistence;
using System.ComponentModel;

namespace StashLaunch.Features.ItemExecution;

/// <summary>
/// 起動の結果。
/// </summary>
/// <param name="Succeeded">開けたかどうか。</param>
/// <param name="IsMissing">対象のファイルやフォルダが見つからなかったかどうか。</param>
/// <param name="Reason">開けなかった理由。開けたときは空。</param>
public sealed record LaunchResult(bool Succeeded, bool IsMissing, string Reason)
{
    /// <summary>開けたときの結果。</summary>
    public static LaunchResult Success { get; } = new(true, false, string.Empty);
}

/// <summary>
/// 項目を開き、起動ログに記録する要求。
/// </summary>
/// <param name="Item">開く項目。</param>
public sealed record LaunchItemCommand(StashItem Item) : ICommand<LaunchResult>;

/// <summary>
/// <see cref="LaunchItemCommand"/> を処理する。
/// </summary>
/// <param name="launcher">対象を開く処理。</param>
/// <param name="database">データベース。</param>
/// <param name="time">現在の日時。</param>
/// <param name="logger">ログの出力先。</param>
public sealed class LaunchItemCommandHandler(IItemLauncher launcher, StashDatabase database, TimeProvider time, ILogger<LaunchItemCommandHandler> logger)
    : ICommandHandler<LaunchItemCommand, LaunchResult>
{
    /// <summary>利用者が UAC の確認を取り消したときのエラー番号。</summary>
    private const int ErrorCancelled = 1223;

    /// <summary>
    /// 項目を開く。見つからない対象は開こうとせずに失敗を返す。
    /// </summary>
    public async ValueTask<LaunchResult> HandleAsync(LaunchItemCommand command, CancellationToken cancellationToken)
    {
        var item = command.Item;

        // 存在の確認も、シェルに開かせるのも、ネットワークの場所では応答を待つことがあるので、UI スレッドの外で行う
        var result = await Task.Run(() => Launch(item), CancellationToken.None);

        // 記録はデータベースを開くので、UI スレッドを止めないよう別のスレッドで行う
        await Task.Run(() => Record(item, result.Succeeded), CancellationToken.None);
        return result;
    }

    /// <summary>
    /// 項目を開く。
    /// </summary>
    /// <param name="item">開く項目。</param>
    /// <returns>結果。</returns>
    private LaunchResult Launch(StashItem item)
    {
        if (!item.Exists())
        {
            logger.LogInformation("起動する対象が見つかりません。{Item}", item.LogName);
            return new(false, true, "見つかりません。移動か削除をされた可能性があります。");
        }

        try
        {
            launcher.Launch(item.Target);
            logger.LogInformation("起動しました。{Item}", item.LogName);
            return LaunchResult.Success;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            logger.LogInformation("起動を取り消しました。{Item}", item.LogName);
            return new(false, false, "起動が取り消されました。");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // 例外のメッセージには対象のパスが入ることがあるので、種類と番号だけを残す
            var code = ex is Win32Exception win32 ? win32.NativeErrorCode : ex.HResult;
            logger.LogWarning("起動できませんでした。{Item} {Error} {Code}", item.LogName, ex.GetType().Name, code);
            return new(false, false, ex.Message);
        }
    }

    /// <summary>
    /// 起動ログに記録する。記録に失敗しても起動の結果は変えない。
    /// </summary>
    /// <param name="item">開いた項目。</param>
    /// <param name="succeeded">開けたかどうか。</param>
    private void Record(StashItem item, bool succeeded)
    {
        try
        {
            using var connection = database.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO launch_log (item_id, target, launched_at, succeeded, kind, display_name) VALUES ($item, $target, $at, $succeeded, $kind, $name);";
            // 登録していない項目(自動のタブやフォルダの展開から開いたもの)は ID を持たないので、空にする
            command.Parameters.AddWithValue("$item", item.Id > 0 ? item.Id : DBNull.Value);
            command.Parameters.AddWithValue("$target", item.Target);
            command.Parameters.AddWithValue("$at", time.GetUtcNow().ToString("O"));
            command.Parameters.AddWithValue("$succeeded", succeeded ? 1 : 0);
            command.Parameters.AddWithValue("$kind", (int)item.Kind);
            command.Parameters.AddWithValue("$name", item.DisplayName);
            command.ExecuteNonQuery();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            // 記録できなくても、起動の結果は返す
            logger.LogWarning(ex, "起動ログに記録できませんでした。{Item}", item.LogName);
        }
    }
}
