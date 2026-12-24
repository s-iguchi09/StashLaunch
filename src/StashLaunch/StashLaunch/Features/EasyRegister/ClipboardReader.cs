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

    /// <summary>中身を取れなかったときに読む回数の上限。</summary>
    private const int MaxAttempts = 6;

    /// <summary>中身を取れなかったときに、次に読むまで待つ時間。</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(50);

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
            return ReadTargets(Clipboard.GetDataObject);
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            // コピーした内容は記録しない
            logger.LogInformation("クリップボードを読めませんでした。{Type} 0x{HResult:X8}", ex.GetType().Name, ex.HResult);
            return [];
        }
    }

    /// <summary>
    /// クリップボードから、登録できるものを読む。中身を取れなければ、少し待って読み直す。
    /// コピーした直後は、クリップボードの履歴などが同時に開いていて、エラーにならずに中身だけ取れないことがあるため。
    /// </summary>
    /// <param name="getData">クリップボードのデータを取る処理。</param>
    /// <returns>パスか URL の一覧。</returns>
    internal static IReadOnlyList<string> ReadTargets(Func<IDataObject?> getData)
    {
        for (var attempt = 1; getData() is { } data; attempt++)
        {
            var isComplete = TryCopy(data, out var copy);

            // ファイルの一覧を取れていないと、文字列から読めたものがあっても、一部だけのことがある
            if (isComplete || attempt == MaxAttempts)
                return ReadTargets(copy);
            Thread.Sleep(RetryInterval);
        }

        return [];
    }

    /// <summary>
    /// 登録に使う形式の中身を写し取る。同じ形式を 2 回読むと、取れたり取れなかったりするので、1 回だけ読む。長すぎる文字列は写さない。
    /// </summary>
    /// <param name="data">クリップボードのデータ。</param>
    /// <param name="copy">写し。取れなかった形式は入らない。</param>
    /// <returns>ある形式の中身をすべて取れたら <see langword="true"/>。</returns>
    private static bool TryCopy(IDataObject data, out DataObject copy)
    {
        copy = new DataObject();
        var isComplete = true;
        foreach (var format in (string[])[DataFormats.FileDrop, StashDropBehavior.UrlFormat, DataFormats.UnicodeText])
        {
            if (!data.GetDataPresent(format))
                continue;

            // 自動変換を許すと、ファイルの一覧を取れなかったときに、先頭の 1 つだけの形式から作った一覧が返る。
            // 残りが抜けたことに気づけないので、元の形式があるときは変換しない
            if (data.GetData(format, autoConvert: !data.GetDataPresent(format, autoConvert: false)) is { } value)
            {
                if (format != DataFormats.UnicodeText || value is not string { Length: > MaxTextLength })
                    copy.SetData(format, value);
            }
            else
            {
                isComplete = false;
            }
        }

        return isComplete;
    }

    /// <summary>
    /// データから、登録できるものを読む。
    /// </summary>
    /// <param name="data">クリップボードのデータ。</param>
    /// <returns>パスか URL の一覧。</returns>
    internal static IReadOnlyList<string> ReadTargets(IDataObject data)
    {
        var paths = new PathInspector();
        var targets = StashDropBehavior.ReadTargets(data);
        return targets.Count > 0
            ? targets.Where(target => Remains(target, paths)).Select(paths.Normalize).ToList()
            : ReadText(data.GetData(DataFormats.UnicodeText) as string, paths);
    }

    /// <summary>
    /// ファイルやフォルダが、コピーした後に消えていないかを調べる。
    /// ネットワークの場所は、窓を出すだけで接続しないよう調べず、残っているとみなす。
    /// </summary>
    /// <param name="target">パスか URL。</param>
    /// <param name="paths">パスの行き先を見分けるもの。</param>
    /// <returns>残っていれば <see langword="true"/>。</returns>
    private static bool Remains(string target, PathInspector paths) =>
        StashDropBehavior.IsWebUrl(target) || (Path.IsPathFullyQualified(target) && (paths.ReachesNetwork(target) || Path.Exists(target)));

    /// <summary>
    /// 文字列の各行が、すべてこの PC にあるパスか URL なら読む。「パスのコピー」が付ける引用符は外す。
    /// </summary>
    /// <param name="text">文字列。</param>
    /// <param name="paths">パスの行き先を見分けるもの。</param>
    /// <returns>パスか URL の一覧。1 行でも違うものがあれば空。</returns>
    private static IReadOnlyList<string> ReadText(string? text, PathInspector paths)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Length > 2 && line[0] == '"' && line[^1] == '"' ? line[1..^1] : line)
            .ToList();
        if (!lines.TrueForAll(line => StashDropBehavior.IsWebUrl(line) || IsLocalPath(line, paths)))
            return [];

        return lines.Select(paths.Normalize).ToList();
    }

    /// <summary>
    /// 文字列が、ドライブの文字から始まり、実際にあるパスかを調べる。
    /// </summary>
    /// <remarks>
    /// ネットワークの場所(<c>\\server\share</c>、割り当てたドライブ、先がネットワークにあるリンク)は受け取らない。あるかを調べるだけで、書かれたサーバーへ接続し、
    /// 利用者の資格情報を送ることがあるため。窓を出すたびに調べるので、利用者の操作の無いまま接続することになる。
    /// </remarks>
    /// <param name="text">調べる文字列。</param>
    /// <param name="paths">パスの行き先を見分けるもの。</param>
    /// <returns>あるパスなら <see langword="true"/>。</returns>
    private static bool IsLocalPath(string text, PathInspector paths) =>
        text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && Path.IsPathFullyQualified(text)
        && !paths.ReachesNetwork(text) && Path.Exists(text);
}
