using Microsoft.Extensions.Logging;
using StashLaunch.Features.StashBoard;
using StashLaunch.Shared;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace StashLaunch.Features.EasyRegister;

/// <summary>
/// クリップボードから、登録できるものを読む。
/// </summary>
public interface IClipboardReader
{
    /// <summary>
    /// コピーされているファイル、フォルダ、URL を読む。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。順番を待つ間に中断されたら、読まない。</param>
    /// <returns>パスか URL の一覧。無ければ空。</returns>
    Task<IReadOnlyList<string>> ReadTargetsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Windows のクリップボードを読む <see cref="IClipboardReader"/>。
/// 中身はコピー元のアプリから取り寄せるので、応答が遅くても UI を止めないよう、専用のスレッドで読む。
/// </summary>
/// <param name="logger">ログの出力先。</param>
public sealed class ClipboardReader(ILogger<ClipboardReader> logger) : IClipboardReader, IDisposable
{
    /// <summary>文字列から読み取る長さの上限。長い文章を調べないため。</summary>
    private const int MaxTextLength = 32 * 1024;

    /// <summary>クリップボードを読む専用スレッド。クリップボードは STA のスレッドからしか読めない。</summary>
    private readonly StaWorker _worker = new("StashLaunch.Clipboard");

    /// <summary>
    /// コピーされているファイル、フォルダ、URL を読む。
    /// </summary>
    /// <param name="cancellationToken">中断の通知。順番を待つ間に中断されたら、読まない。応答の遅いアプリを待つ間に、窓の出し入れの分だけ読み取りが溜まらないようにするため。</param>
    /// <returns>パスか URL の一覧。無いときと、ほかのアプリが使っていて読めないときは空。</returns>
    public Task<IReadOnlyList<string>> ReadTargetsAsync(CancellationToken cancellationToken) =>
        _worker.RunAsync(() => cancellationToken.IsCancellationRequested ? [] : Read());

    /// <summary>
    /// 専用スレッドを終える。
    /// </summary>
    public void Dispose() => _worker.Dispose();

    /// <summary>
    /// クリップボードを読む。専用スレッドで動く。
    /// </summary>
    /// <returns>パスか URL の一覧。</returns>
    private IReadOnlyList<string> Read()
    {
        try
        {
            return Clipboard.GetDataObject() is { } data ? ReadTargets(data) : [];
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            // コピーした内容は記録しない
            logger.LogInformation("クリップボードを読めませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
            return [];
        }
    }

    /// <summary>
    /// データから、登録できるものを読む。
    /// </summary>
    /// <param name="data">クリップボードのデータ。</param>
    /// <returns>パスか URL の一覧。</returns>
    internal static IReadOnlyList<string> ReadTargets(IDataObject data)
    {
        var targets = StashDropBehavior.ReadTargets(data);
        return targets.Count > 0 ? targets.Where(Remains).Select(Normalize).ToList() : ReadText(data.GetData(DataFormats.UnicodeText) as string);
    }

    /// <summary>
    /// ファイルやフォルダが、コピーした後に消えていないかを調べる。
    /// ネットワークの場所は、窓を出すだけで接続しないよう調べず、残っているとみなす。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>残っていれば <see langword="true"/>。</returns>
    private static bool Remains(string target) =>
        StashDropBehavior.IsWebUrl(target) || StashTarget.IsRemotePath(target) || Path.Exists(target);

    /// <summary>
    /// 文字列の各行が、すべてこの PC にあるパスか URL なら読む。「パスのコピー」が付ける引用符は外す。
    /// </summary>
    /// <param name="text">文字列。</param>
    /// <returns>パスか URL の一覧。1 行でも違うものがあれば空。</returns>
    private static IReadOnlyList<string> ReadText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength)
            return [];

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Length > 2 && line[0] == '"' && line[^1] == '"' ? line[1..^1] : line)
            .ToList();
        if (!lines.TrueForAll(line => StashDropBehavior.IsWebUrl(line) || IsLocalPath(line)))
            return [];

        return lines.Select(Normalize).ToList();
    }

    /// <summary>
    /// 末尾の区切りや「/」の違いで、同じ場所を別のものとして登録しないよう、パスの書き方をそろえる。
    /// URL はそのまま返す。ネットワークの場所も、短い名前(<c>~</c> を含む名前)を直すために接続することがあるので、そのまま返す。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <returns>そろえたパスか、そのままの URL。</returns>
    private static string Normalize(string target) =>
        StashDropBehavior.IsWebUrl(target) || StashTarget.IsRemotePath(target) || !Path.IsPathFullyQualified(target)
            ? target
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));

    /// <summary>
    /// 文字列が、ドライブの文字から始まり、実際にあるパスかを調べる。
    /// </summary>
    /// <remarks>
    /// ネットワークの場所(<c>\\server\share</c> と、割り当てたドライブ)は受け取らない。あるかを調べるだけで、書かれたサーバーへ接続し、
    /// 利用者の資格情報を送ることがあるため。窓を出すたびに調べるので、利用者の操作の無いまま接続することになる。
    /// </remarks>
    /// <param name="text">調べる文字列。</param>
    /// <returns>あるパスなら <see langword="true"/>。</returns>
    private static bool IsLocalPath(string text) =>
        text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && Path.IsPathFullyQualified(text)
        && !StashTarget.IsRemotePath(text) && Path.Exists(text);
}
