using Microsoft.Win32;
using StashLaunch.Shared;

namespace StashLaunch.Features.Startup;

/// <summary>
/// レジストリの、利用者ごとの Run キーへの登録。
/// </summary>
/// <param name="paths">データの置き場所。置き場所ごとに別の名前で登録し、動作確認用の本体が常駐中の本体の登録を変えないようにする。</param>
public sealed class RunKeyStartupEntry(AppPaths paths) : IStartupEntry
{
    /// <summary>サインインしたときに始めるコマンドを並べるキー。</summary>
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>「スタートアップ アプリ」でのオンとオフを Windows が記録するキー。</summary>
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <inheritdoc/>
    /// <remarks>
    /// 記録の形は公開されていない。先頭のバイトが奇数ならオフとして扱い、記録が無いか読み取れなければオンとみなす。
    /// </remarks>
    public bool IsBlocked
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return key?.GetValue(paths.InstanceName) is byte[] { Length: > 0 } state && state[0] % 2 == 1;
        }
    }

    /// <inheritdoc/>
    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(paths.InstanceName) as string;
    }

    /// <inheritdoc/>
    public void Write(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(paths.InstanceName, command);
    }

    /// <inheritdoc/>
    public void Delete()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(paths.InstanceName, throwOnMissingValue: false);
    }
}
