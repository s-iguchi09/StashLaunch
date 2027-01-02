using System.IO;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューから本体への要求。
/// </summary>
/// <param name="TabId">登録先のタブの ID。最初のタブなら <see langword="null"/>。</param>
/// <param name="Paths">選んだファイルやフォルダのパス。</param>
public sealed record RegisterRequest(long? TabId, IReadOnlyList<string> Paths);

/// <summary>
/// 右クリックメニューから本体へパスを送るときの形式。右クリックメニューの DLL と本体の両方で使う。
/// </summary>
/// <remarks>
/// 先頭の 4 バイトに本文の長さ(リトルエンディアン)を置き、続けて UTF-8 の本文を置く。本文はパスを改行(\n)でつないだもの。
/// 登録先のタブを選んだときは、最初の行に <see cref="TabLinePrefix"/> とタブの ID を置く。
/// 受け手は、長さのとおりに受け取れたときだけ登録する。送り手は期限付きで送るので、途中で切れることがあるため。
/// </remarks>
internal static class RegisterProtocol
{
    /// <summary>本体が待ち受ける名前付きパイプの名前(既定のデータの置き場所のとき)。</summary>
    public const string PipeName = "StashLaunch.Register";

    /// <summary>長さを書く部分のバイト数。</summary>
    public const int HeaderSize = sizeof(int);

    /// <summary>本文の長さの上限。これを超える長さが届いたら、壊れたものとして捨てる。</summary>
    public const int MaxBodySize = 4 * 1024 * 1024;

    /// <summary>登録先のタブを示す、本文の最初の行の始まり。パスには使えない文字を含めて、パスと区別する。</summary>
    private const string TabLinePrefix = "?tab=";

    /// <summary>本体を起動するときに渡す引数。ウィンドウを開かずに常駐だけを始める(すでに常駐していれば何もしない)。</summary>
    public const string BackgroundArgument = "--background";

    /// <summary>
    /// 右クリックメニューの項目を隠す印のファイル(中身は空)の場所を返す。このファイルがあれば隠し、なければ出す。
    /// </summary>
    /// <remarks>
    /// パッケージの登録と削除には数秒かかるので、出す/外すの切り替えはこのファイルで行い、登録は残しておく。
    /// 右クリックメニューは置き場所を変えていない本体へ送るので、印も既定のデータの置き場所(%AppData%\StashLaunch)に置く。
    /// </remarks>
    /// <returns>印のファイルのパス。</returns>
    public static string GetHiddenMarkerPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StashLaunch", "contextmenu-hidden");

    /// <summary>
    /// 要求を、送る形にする。
    /// </summary>
    /// <param name="request">要求。</param>
    /// <returns>送るバイト列。</returns>
    public static byte[] Encode(RegisterRequest request)
    {
        var body = Encoding.UTF8.GetBytes(string.Join('\n', request.TabId is { } tabId
            ? [TabLinePrefix + tabId.ToString(CultureInfo.InvariantCulture), .. request.Paths]
            : request.Paths));
        var message = new byte[HeaderSize + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(message, body.Length);
        body.CopyTo(message, HeaderSize);
        return message;
    }

    /// <summary>
    /// 要求を、送る形にする。本文が <see cref="MaxBodySize"/> を超えるときは、受け手に捨てられないよう、超えない数ずつに分ける。
    /// </summary>
    /// <param name="request">要求。</param>
    /// <returns>1回の接続で1つずつ送るバイト列。パスの順。</returns>
    public static IEnumerable<byte[]> EncodeAll(RegisterRequest request)
    {
        // タブの行の分は、ID の桁数によらず足りる長さを空けておく
        const int available = MaxBodySize - 64;
        var paths = new List<string>();
        var size = 0;
        foreach (var path in request.Paths)
        {
            var length = Encoding.UTF8.GetByteCount(path) + 1;
            if (paths.Count > 0 && size + length > available)
            {
                yield return Encode(request with { Paths = paths });
                paths = [];
                size = 0;
            }

            paths.Add(path);
            size += length;
        }

        if (paths.Count > 0)
            yield return Encode(request with { Paths = paths });
    }

    /// <summary>
    /// 先頭の 4 バイトから、本文の長さを読む。
    /// </summary>
    /// <param name="header">先頭の 4 バイト。</param>
    /// <param name="length">本文の長さ。</param>
    /// <returns>長さが 0 以上、上限以下なら <see langword="true"/>。</returns>
    public static bool TryReadLength(ReadOnlySpan<byte> header, out int length)
    {
        length = BinaryPrimitives.ReadInt32LittleEndian(header);
        return length is >= 0 and <= MaxBodySize;
    }

    /// <summary>
    /// 本文を要求に戻す。空の行は捨てる。
    /// </summary>
    /// <param name="body">本文。</param>
    /// <returns>要求。</returns>
    public static RegisterRequest DecodeBody(ReadOnlySpan<byte> body)
    {
        var lines = Encoding.UTF8.GetString(body).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines is [var first, .. var paths]
            && first.StartsWith(TabLinePrefix, StringComparison.Ordinal)
            && long.TryParse(first.AsSpan(TabLinePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var tabId)
            ? new(tabId, paths)
            : new(null, lines);
    }
}
