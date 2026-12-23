using StashLaunch.Shared.Mediator;
using System.IO;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 設定を保存する要求。保存できたら、設定を使う画面へすぐに反映される。
/// </summary>
/// <param name="Settings">新しい設定。</param>
public sealed record SaveSettingsCommand(AppSettings Settings) : ICommand<bool>;

/// <summary>
/// <see cref="SaveSettingsCommand"/> を処理する。
/// </summary>
/// <param name="store">設定の保存先。</param>
public sealed class SaveSettingsCommandHandler(SettingsStore store) : ICommandHandler<SaveSettingsCommand, bool>
{
    /// <summary>
    /// 設定を保存する。
    /// </summary>
    /// <returns>保存できたら <see langword="true"/>。ファイルに書き込めなかったら <see langword="false"/>。</returns>
    public ValueTask<bool> HandleAsync(SaveSettingsCommand command, CancellationToken cancellationToken)
    {
        try
        {
            store.Save(command.Settings);
            return ValueTask.FromResult(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult(false);
        }
    }
}
