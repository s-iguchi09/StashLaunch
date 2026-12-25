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
            if (app?.GetValue("UninstallString") is string { Length: > 0 } command)
                commands.Add(command);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // 読んでいる間にアンインストールされたものなど。このアプリだけ飛ばす
        }
    }
}
