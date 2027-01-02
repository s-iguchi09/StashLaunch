using Microsoft.Extensions.Logging;
using StashLaunch.Shared.Interop;
using StashLaunch.Shared.Mediator;
using StashLaunch.ShellExtension;
using System.IO;
using System.Security;

namespace StashLaunch.Features.Startup;

/// <summary>
/// Windows の起動時に始めるか、始めないかを変える要求。
/// </summary>
/// <param name="Enabled">始めるなら <see langword="true"/>。</param>
public sealed record SetStartupEnabledCommand(bool Enabled) : ICommand<StartupChangeResult>;

/// <summary>
/// Windows の起動時に始めるかを変えた結果。
/// </summary>
/// <param name="Succeeded">できたかどうか。</param>
/// <param name="Reason">できなかった理由(利用者に見せる文)。できたときは空。</param>
public sealed record StartupChangeResult(bool Succeeded, string Reason);

/// <summary>
/// <see cref="SetStartupEnabledCommand"/> を処理する。
/// </summary>
/// <param name="entry">登録。</param>
/// <param name="logger">ログの出力先。</param>
/// <param name="isPackaged">本体がパッケージの環境で動いているかを返す処理。</param>
public sealed class SetStartupEnabledCommandHandler(
    IStartupEntry entry,
    ILogger<SetStartupEnabledCommandHandler> logger,
    Func<bool> isPackaged)
    : ICommandHandler<SetStartupEnabledCommand, StartupChangeResult>
{
    /// <summary>Windows の設定でオフになっているときのお知らせ。</summary>
    public const string BlockedMessage = "Windows の設定の「スタートアップ アプリ」でオフになっています。そちらでオンにしてください。";

    /// <summary>
    /// 実際の環境の判定で初期化する。
    /// </summary>
    /// <param name="entry">登録。</param>
    /// <param name="logger">ログの出力先。</param>
    public SetStartupEnabledCommandHandler(IStartupEntry entry, ILogger<SetStartupEnabledCommandHandler> logger)
        : this(entry, logger, Kernel32.HasPackageIdentity)
    {
    }

    /// <summary>登録するコマンド。ウィンドウを開かずに常駐を始める。</summary>
    internal static string CommandLine { get; } = $"\"{Environment.ProcessPath}\" {RegisterProtocol.BackgroundArgument}";

    /// <summary>
    /// 登録するか、登録を消す。
    /// </summary>
    /// <returns>結果。</returns>
    public ValueTask<StartupChangeResult> HandleAsync(SetStartupEnabledCommand command, CancellationToken cancellationToken)
    {
        // パッケージの環境で動いている本体は、レジストリへの書き込みが別の場所へ移され、Windows から見えない
        if (isPackaged())
        {
            logger.LogWarning("パッケージの環境で動いているため、Windows の起動時に始める登録を変えません。");
            return new(new StartupChangeResult(false, "StashLaunch を終了し、スタートメニューなどから起動し直してから、もう一度選んでください。"));
        }

        try
        {
            if (!command.Enabled)
            {
                entry.Delete();
                logger.LogInformation("Windows の起動時に始める登録を消しました。");
                return new(new StartupChangeResult(true, string.Empty));
            }

            entry.Write(CommandLine);
            logger.LogInformation("Windows の起動時に始めるよう登録しました。");

            // 利用者が Windows の設定でオフにしたものは、勝手にオンに戻さない
            return new(entry.IsBlocked
                ? new StartupChangeResult(false, BlockedMessage)
                : new StartupChangeResult(true, string.Empty));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            logger.LogWarning(ex, "Windows の起動時に始める登録を変えられませんでした。");
            return new(new StartupChangeResult(false, "Windows の起動時に始める設定を変えられませんでした。詳しくはログを確かめてください。"));
        }
    }
}
