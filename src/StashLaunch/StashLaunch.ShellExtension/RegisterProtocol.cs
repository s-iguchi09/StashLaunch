using System.IO;
using System.Buffers.Binary;
using System.Text;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューから本体へパスを送るときの形式。右クリックメニューの DLL と本体の両方で使う。
/// </summary>
/// <remarks>
/// 先頭の 4 バイトに本文の長さ(リトルエンディアン)を置き、続けて UTF-8 の本文を置く。本文はパスを改行(\n)でつないだもの。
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

    /// <summary>本体を起動するときに渡す引数。窓を出さずに常駐だけを始める(すでに常駐していれば何もしない)。</summary>
    public const string BackgroundArgument = "--background";

    /// <summary>
    /// 右クリックメニューの項目を隠す印のファイル(中身は空)の場所を返す。このファイルがあれば隠し、無ければ出す。
    /// </summary>
    /// <remarks>
    /// パッケージの登録と削除には数秒かかるので、出す/外すの切り替えはこのファイルで行い、登録は残しておく。
    /// 右クリックメニューは置き場所を変えていない本体へ送るので、印も既定のデータの置き場所(%AppData%\StashLaunch)に置く。
    /// </remarks>
    /// <returns>印のファイルのパス。</returns>
    public static string GetHiddenMarkerPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StashLaunch", "contextmenu-hidden");

    /// <summary>
    /// パスの一覧を、送る形にする。
    /// </summary>
    /// <param name="paths">パスの一覧。</param>
    /// <returns>送るバイト列。</returns>
    public static byte[] Encode(IReadOnlyList<string> paths)
    {
        var body = Encoding.UTF8.GetBytes(string.Join('\n', paths));
        var message = new byte[HeaderSize + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(message, body.Length);
        body.CopyTo(message, HeaderSize);
        return message;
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
    /// 本文をパスの一覧に戻す。空の行は捨てる。
    /// </summary>
    /// <param name="body">本文。</param>
    /// <returns>パスの一覧。</returns>
    public static IReadOnlyList<string> DecodeBody(ReadOnlySpan<byte> body) =>
        Encoding.UTF8.GetString(body).Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
