using Microsoft.Win32;
using System.IO;
using System.Security;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// Windows の「インストールされているアプリ」に登録されている、アンインストールの命令を読む。
/// </summary>
public static class UninstallCommandReader
{
    /// <summary>登録されているキー。</summary>
    private const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>
    /// すべてのアプリの、アンインストールの命令を読む。読めないものは飛ばす。
    /// </summary>
    /// <remarks>
    /// 追加、更新、削除を1つで行う管理用のアプリ(Qt の Maintenance Tool など)は、普通に開くのと見分けられないので含めない。
    /// </remarks>
    /// <returns>アンインストールの命令。</returns>
    public static IReadOnlyCollection<string> Read()
    {
        var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hive, view) in new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Default),
        })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var list = root.OpenSubKey(KeyPath);
                foreach (var name in list?.GetSubKeyNames() ?? [])
                    AddCommand(commands, list!, name);
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
            {
                // 読めなければ、アンインストーラーを見分けられずに一覧に残るだけなので、ほかの場所を読む
            }
        }

        return commands;
    }

    /// <summary>
    /// 1つのアプリの、アンインストールの命令を足す。
    /// </summary>
    /// <param name="commands">足す先。</param>
    /// <param name="list">アプリが並ぶキー。</param>
    /// <param name="name">アプリのキーの名前。</param>
    private static void AddCommand(HashSet<string> commands, RegistryKey list, string name)
    {
        try
        {
            using var app = list.OpenSubKey(name);
            if (app?.GetValue("UninstallString") is string { Length: > 0 } command
                && !IsManagementApp(command, app.GetValue("ModifyPath") as string))
                commands.Add(command);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // 読んでいる間にアンインストールされたものなど。このアプリだけ飛ばす
        }
    }

    /// <summary>
    /// アンインストールの命令が、変更の命令と同じ実行ファイルを、引数を付けずに開くだけのものかを調べる。
    /// </summary>
    /// <param name="uninstall">アンインストールの命令。</param>
    /// <param name="modify">変更の命令。無ければ <see langword="null"/>。</param>
    /// <returns>管理用のアプリを開くだけなら <see langword="true"/>。</returns>
    internal static bool IsManagementApp(string uninstall, string? modify)
    {
        // 引数にも実行ファイルが書かれていることがあるので、「.exe」が最後に1つだけあるときに、引数が無いとみなす
        var opened = uninstall.Trim().Trim('"');
        return modify is not null
            && opened.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !opened[..^".exe".Length].Contains(".exe", StringComparison.OrdinalIgnoreCase)
            && AppListFilter.ArgumentsFor(modify.Trim(), opened) is not null;
    }
}
