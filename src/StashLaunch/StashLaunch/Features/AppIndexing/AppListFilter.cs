using System.Collections.Frozen;
using System.IO;
using System.Text.RegularExpressions;

namespace StashLaunch.Features.AppIndexing;

/// <summary>
/// Windows の「すべてのアプリ」に混ざる、説明書や Web サイト、フォルダ、アンインストーラーへのショートカットを見分ける。
/// </summary>
public static partial class AppListFilter
{
    /// <summary>
    /// 起動するとアプリとして動くファイルの拡張子。文書の種類は数えきれず、フォルダは拡張子が無いので、外す方ではなく並べる方を決める。
    /// </summary>
    private static readonly FrozenSet<string> AppExtensions = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        ".exe", ".com", ".bat", ".cmd", ".msc", ".cpl", ".scr", ".hta", ".rdp",
        ".appref-ms", ".application", ".jar", ".jnlp",
        ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".py", ".pyw", ".pyz", ".ahk");

    /// <summary>
    /// アプリの一覧に並べるかを調べる。リンク先がアプリとして動くものを並べ、アンインストーラーは、はっきり見分けられるものだけを外す。
    /// </summary>
    /// <param name="target">ショートカットのリンク先。ストアアプリのように無ければ <see langword="null"/>。</param>
    /// <param name="arguments">リンク先に渡す引数。無ければ <see langword="null"/>。</param>
    /// <param name="uninstallCommands">Windows に登録されている、アンインストールの命令。</param>
    /// <returns>並べるなら <see langword="true"/>。</returns>
    public static bool IsApp(string? target, string? arguments, IReadOnlyCollection<string> uninstallCommands)
    {
        // ストアアプリにはリンク先が無い。「::{…}」は、エクスプローラーやコントロール パネルなど、Windows の一部
        if (string.IsNullOrWhiteSpace(target) || target.StartsWith("::", StringComparison.Ordinal))
            return true;

        // 「steam:」のような専用のリンクは、アプリやゲームを起動する。Web サイトだけを外す
        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && !uri.IsFile)
            return uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps;

        return AppExtensions.Contains(Path.GetExtension(target)) && !IsUninstaller(target, arguments ?? "", uninstallCommands);
    }

    /// <summary>
    /// アンインストーラーかを調べる。
    /// </summary>
    /// <remarks>
    /// 同じ実行ファイルに引数を付けてアンインストールするアプリがあるので、実行ファイルだけでなく引数も比べる。
    /// </remarks>
    /// <param name="target">ショートカットのリンク先。</param>
    /// <param name="arguments">リンク先に渡す引数。</param>
    /// <param name="uninstallCommands">Windows に登録されている、アンインストールの命令。</param>
    /// <returns>アンインストーラーなら <see langword="true"/>。</returns>
    private static bool IsUninstaller(string target, string arguments, IReadOnlyCollection<string> uninstallCommands)
    {
        arguments = arguments.Trim();
        if (Path.GetFileName(target).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            // Windows Installer には「/I{製品}」と登録されていることが多く、命令どうしでは比べられない。
            // 削除の指定は「REBOOT=…」などの後にも書けるので、引用符の中を除いて探す
            return MsiRemoveOption().IsMatch(QuotedText().Replace(arguments, ""));
        }

        return uninstallCommands.Any(command => ArgumentsFor(command.Trim(), target) is { } registered
            && registered.Equals(arguments, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 命令が指定した実行ファイルを動かすものなら、その引数を取り出す。
    /// </summary>
    /// <param name="command">命令。実行ファイルは、引用符で囲まれていることも、空白を含むのに囲まれていないこともある。</param>
    /// <param name="executable">実行ファイルのパス。</param>
    /// <returns>引数。違う実行ファイルなら <see langword="null"/>。</returns>
    internal static string? ArgumentsFor(string command, string executable)
    {
        var quoted = $"\"{executable}\"";
        var head = command.StartsWith('"') ? quoted : executable;
        if (!command.StartsWith(head, StringComparison.OrdinalIgnoreCase))
            return null;

        var rest = command[head.Length..];
        return rest.Length == 0 || char.IsWhiteSpace(rest[0]) ? rest.Trim() : null;
    }

    /// <summary>
    /// msiexec の引数のうち、削除を指定するものに当てはまる形。「/x{製品}」のように、製品を続けて書くこともある。
    /// </summary>
    /// <returns>正規表現。</returns>
    [GeneratedRegex(@"(?<!\S)(?:[/-]x|[/-]uninstall)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MsiRemoveOption();

    /// <summary>
    /// 引用符で囲まれた部分。
    /// </summary>
    /// <returns>正規表現。</returns>
    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex QuotedText();
}
