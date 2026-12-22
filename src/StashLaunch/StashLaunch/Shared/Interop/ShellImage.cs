using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// シェルからアイコンの画像を取り出すための関数と COM のインターフェイス。
/// </summary>
internal static class ShellImage
{
    /// <summary>求めた大きさより大きい画像でもよい。</summary>
    public const int SIIGBF_BIGGERSIZEOK = 0x01;

    /// <summary>サムネイルではなくアイコンを返す。</summary>
    public const int SIIGBF_ICONONLY = 0x04;

    /// <summary>関連付けの、実行ファイルのパスを求める。</summary>
    public const int ASSOCSTR_EXECUTABLE = 2;

    /// <summary>DIB の色をそのまま扱う。</summary>
    public const uint DIB_RGB_COLORS = 0;

    /// <summary><see cref="IShellItemImageFactory"/> の ID。</summary>
    public static readonly Guid IShellItemImageFactoryId = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>
    /// パスからシェルの項目を作り、指定のインターフェイスで返す。
    /// </summary>
    /// <param name="path">パス。</param>
    /// <param name="bindContext">使わない。0 を渡す。</param>
    /// <param name="riid">求めるインターフェイスの ID。</param>
    /// <param name="item">作った項目。</param>
    /// <returns>HRESULT。</returns>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHCreateItemFromParsingName(
        string path,
        nint bindContext,
        in Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    /// <summary>
    /// ファイルの種類やプロトコルに関連付けられた情報を求める。
    /// </summary>
    /// <param name="flags">動きの指定。</param>
    /// <param name="str">求める情報の種類。</param>
    /// <param name="association">拡張子かプロトコル。</param>
    /// <param name="extra">動詞。</param>
    /// <param name="output">結果を書く先。</param>
    /// <param name="length">書く先の長さ。成功すると結果の長さになる。</param>
    /// <returns>HRESULT。</returns>
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int AssocQueryStringW(int flags, int str, string association, string? extra, char[] output, ref uint length);

    /// <summary>
    /// GDI のオブジェクトの情報を読む。
    /// </summary>
    /// <param name="handle">オブジェクト。</param>
    /// <param name="size">書く先の大きさ。</param>
    /// <param name="bitmap">書く先。</param>
    /// <returns>書いたバイト数。失敗すると 0。</returns>
    [DllImport("gdi32.dll")]
    public static extern int GetObjectW(nint handle, int size, out BITMAP bitmap);

    /// <summary>
    /// ビットマップの画素を DIB の形式で読む。
    /// </summary>
    /// <param name="dc">デバイスコンテキスト。</param>
    /// <param name="bitmap">ビットマップ。</param>
    /// <param name="start">読み始める行。</param>
    /// <param name="lines">読む行数。</param>
    /// <param name="bits">画素を書く先。</param>
    /// <param name="info">求める形式。</param>
    /// <param name="usage">色の扱い。</param>
    /// <returns>読んだ行数。失敗すると 0。</returns>
    [DllImport("gdi32.dll")]
    public static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);

    /// <summary>
    /// 画面と同じ形式のメモリ上のデバイスコンテキストを作る。
    /// </summary>
    /// <param name="dc">元にするデバイスコンテキスト。0 なら画面。</param>
    /// <returns>作ったデバイスコンテキスト。</returns>
    [DllImport("gdi32.dll")]
    public static extern nint CreateCompatibleDC(nint dc);

    /// <summary>
    /// <see cref="CreateCompatibleDC"/> で作ったものを消す。
    /// </summary>
    /// <param name="dc">デバイスコンテキスト。</param>
    /// <returns>成功すれば <see langword="true"/>。</returns>
    [DllImport("gdi32.dll")]
    public static extern bool DeleteDC(nint dc);

    /// <summary>
    /// GDI のオブジェクトを消す。
    /// </summary>
    /// <param name="handle">オブジェクト。</param>
    /// <returns>成功すれば <see langword="true"/>。</returns>
    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(nint handle);

    /// <summary>
    /// シェルの項目から、指定の大きさの画像を取り出す。
    /// </summary>
    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory
    {
        /// <summary>
        /// 画像を HBITMAP で返す。
        /// </summary>
        /// <param name="size">求める大きさ。</param>
        /// <param name="flags">動きの指定。</param>
        /// <param name="bitmap">画像。使い終わったら <see cref="DeleteObject"/> で消す。</param>
        /// <returns>HRESULT。</returns>
        [PreserveSig]
        int GetImage(SIZE size, int flags, out nint bitmap);
    }

    /// <summary>
    /// 幅と高さ。
    /// </summary>
    /// <param name="cx">幅。</param>
    /// <param name="cy">高さ。</param>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct SIZE(int cx, int cy)
    {
        /// <summary>幅。</summary>
        public readonly int Cx = cx;

        /// <summary>高さ。</summary>
        public readonly int Cy = cy;
    }

    /// <summary>
    /// ビットマップの情報。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAP
    {
        /// <summary>種類。</summary>
        public int Type;

        /// <summary>幅。</summary>
        public int Width;

        /// <summary>高さ。</summary>
        public int Height;

        /// <summary>1 行のバイト数。</summary>
        public int WidthBytes;

        /// <summary>面の数。</summary>
        public ushort Planes;

        /// <summary>1 画素のビット数。</summary>
        public ushort BitsPixel;

        /// <summary>画素の場所。</summary>
        public nint Bits;
    }

    /// <summary>
    /// DIB の形式。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        /// <summary>この構造体の大きさ。</summary>
        public int Size;

        /// <summary>幅。</summary>
        public int Width;

        /// <summary>高さ。負の値なら上の行から並ぶ。</summary>
        public int Height;

        /// <summary>面の数。常に 1。</summary>
        public ushort Planes;

        /// <summary>1 画素のビット数。</summary>
        public ushort BitCount;

        /// <summary>圧縮の方式。</summary>
        public uint Compression;

        /// <summary>画素のバイト数。</summary>
        public uint SizeImage;

        /// <summary>横の解像度。</summary>
        public int XPelsPerMeter;

        /// <summary>縦の解像度。</summary>
        public int YPelsPerMeter;

        /// <summary>使う色の数。</summary>
        public uint ClrUsed;

        /// <summary>重要な色の数。</summary>
        public uint ClrImportant;
    }
}
