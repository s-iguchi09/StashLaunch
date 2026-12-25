using Microsoft.Win32;
using StashLaunch.Shared;
using System.IO;
using System.Security;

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

    /// <summary>利用者が Windows の「スタートアップ アプリ」で、始めないようにしているかどうか。</summary>
    /// <remarks>
    /// 記録の形は公開されていない。先頭のバイトが奇数ならオフとして扱い、記録が無いか読み取れなければオンとみなす。
    /// </remarks>
    public bool IsBlocked
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                return key?.GetValue(paths.InstanceName) is byte[] { Length: > 0 } state && state[0] % 2 == 1;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
            {
                // 登録そのものはできているので、記録を読めないだけで失敗にしない
                return false;
            }
        }
    }

    /// <summary>
    /// Run キーに登録しているコマンドを読む。
    /// </summary>
    /// <returns>コマンド。登録していなければ <see langword="null"/>。</returns>
    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(paths.InstanceName) as string;
    }

    /// <summary>
    /// Run キーにコマンドを登録する。前の登録は置き換える。
    /// </summary>
    /// <param name="command">コマンド。</param>
    public void Write(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(paths.InstanceName, command);
    }

    /// <summary>
    /// Run キーから登録を消す。登録していなければ何もしない。
    /// </summary>
    public void Delete()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(paths.InstanceName, throwOnMissingValue: false);
    }
}
