using Microsoft.Extensions.Logging;
using StashLaunch.Shared;
using StashLaunch.Shared.Interop;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StashLaunch.Features.StashBoard;

/// <summary>
/// 項目のアイコンを取り出し、メモリとディスクにためておく。取り出しは UI のスレッドの外で行う。
/// </summary>
public sealed class IconCache : IDisposable
{
    /// <summary>取り出すアイコンの大きさ(ピクセル)。拡大率 150% の画面でもぼやけない大きさにする。</summary>
    public const int PixelSize = 64;

    /// <summary>URL の項目で共有する、ブラウザのアイコンのキー。</summary>
    private const string BrowserKey = "url-browser";

    /// <summary>キャッシュのファイルを置くフォルダ。</summary>
    private readonly string _directory;

    /// <summary>ログの出力先。</summary>
    private readonly ILogger<IconCache> _logger;

    /// <summary>取り出し中か取り出し済みのアイコン。キーは項目の種類と対象。</summary>
    private readonly ConcurrentDictionary<string, Task<ImageSource?>> _memory = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>この PC の中の項目と URL のために、シェルを呼ぶ専用スレッド。</summary>
    private readonly StaWorker _localWorker = new("StashLaunch.IconCache.Local");

    /// <summary>ネットワークの場所の項目のために、シェルを呼ぶ専用スレッド。応答を待つ間、ほかの項目を止めないよう分ける。</summary>
    private readonly StaWorker _remoteWorker = new("StashLaunch.IconCache.Remote");

    /// <summary>
    /// キャッシュの置き場所を指定して初期化する。
    /// </summary>
    /// <param name="paths">データの置き場所。</param>
    /// <param name="logger">ログの出力先。</param>
    public IconCache(AppPaths paths, ILogger<IconCache> logger)
    {
        _directory = paths.IconCacheDirectory;
        _logger = logger;
    }

    /// <summary>
    /// 項目のアイコンを取得する。ディスクにあればそれを読み、無ければシェルから取り出して保存する。
    /// 対象が見つからなくなっていても、前に保存したアイコンがあればそれを返す。
    /// </summary>
    /// <param name="item">項目。</param>
    /// <returns>アイコン。取り出せないときは <see langword="null"/>。</returns>
    public Task<ImageSource?> GetAsync(StashItem item)
    {
        var key = item.Kind == StashItemKind.Url ? BrowserKey : $"{item.Kind}:{item.Target}";
        var task = _memory.GetOrAdd(key, k => (item.IsRemote ? _remoteWorker : _localWorker).RunAsync(() => Load(k, item)));

        // 取り出せなかった結果は覚えない。ネットワークのつながらない間などの一時的な失敗でも、次に開くときに取り直す
        _ = task.ContinueWith(
            t =>
            {
                if (!t.IsCompletedSuccessfully || t.Result is null)
                    _memory.TryRemove(new KeyValuePair<string, Task<ImageSource?>>(key, t));
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return task;
    }

    /// <summary>
    /// 専用スレッドを止める。
    /// </summary>
    public void Dispose()
    {
        _localWorker.Dispose();
        _remoteWorker.Dispose();
    }

    /// <summary>
    /// アイコンを読むか、取り出して保存する。専用スレッドで動く。
    /// </summary>
    /// <param name="key">キー。</param>
    /// <param name="item">項目。</param>
    /// <returns>アイコン。取り出せないときは <see langword="null"/>。</returns>
    private ImageSource? Load(string key, StashItem item)
    {
        try
        {
            // URL はそのときの既定のブラウザの絵を使う。ブラウザを変えたら別のファイルになるよう、パスもキーに入れる
            var browser = item.Kind == StashItemKind.Url ? FindBrowser() : null;
            if (item.Kind == StashItemKind.Url && browser is null)
                return null;

            var file = Path.Combine(_directory, ToFileName(browser is null ? key : $"{key}:{browser}"));
            if (File.Exists(file) && TryReadPng(file, out var cached))
                return cached;

            // アプリ(shell:AppsFolder\ に続く名前)はファイルではないので、有無はシェルに任せる
            var source = browser ?? item.Target;
            if (item.Kind != StashItemKind.App && !(File.Exists(source) || Directory.Exists(source)))
                return null;

            var image = Extract(source);
            if (image is not null)
                TryWritePng(file, image);
            return image;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // 例外のメッセージには対象のパスが入ることがあるので、種類と番号だけを残す
            _logger.LogWarning("アイコンを取り出せませんでした。{Item} {Error} 0x{Code:X8}", item.LogName, ex.GetType().Name, ex.HResult);
            return null;
        }
    }

    /// <summary>
    /// シェルからアイコンの画像を取り出す。
    /// </summary>
    /// <param name="path">ファイルかフォルダのパス。</param>
    /// <returns>画像。取り出せないときは <see langword="null"/>。</returns>
    private static BitmapSource? Extract(string path)
    {
        if (ShellImage.SHCreateItemFromParsingName(path, 0, ShellImage.IShellItemImageFactoryId, out var factory) < 0)
            return null;

        try
        {
            var size = new ShellImage.SIZE(PixelSize, PixelSize);
            if (factory.GetImage(size, ShellImage.SIIGBF_BIGGERSIZEOK | ShellImage.SIIGBF_ICONONLY, out var bitmap) < 0)
                return null;

            try
            {
                return ToBitmapSource(bitmap);
            }
            finally
            {
                ShellImage.DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>
    /// HBITMAP を、透明度を保ったまま WPF の画像にする。
    /// <c>Imaging.CreateBitmapSourceFromHBitmap</c> は透明な部分が黒くなるため使わない。
    /// </summary>
    /// <param name="bitmap">32 ビットの HBITMAP。</param>
    /// <returns>画像。読めないときは <see langword="null"/>。</returns>
    private static BitmapSource? ToBitmapSource(nint bitmap)
    {
        if (ShellImage.GetObjectW(bitmap, Marshal.SizeOf<ShellImage.BITMAP>(), out var info) == 0 || info.Width <= 0 || info.Height <= 0)
            return null;

        var header = new ShellImage.BITMAPINFOHEADER
        {
            Size = Marshal.SizeOf<ShellImage.BITMAPINFOHEADER>(),
            Width = info.Width,
            Height = -info.Height, // 上の行から順に受け取る
            Planes = 1,
            BitCount = 32,
        };
        var stride = info.Width * 4;
        var pixels = new byte[stride * info.Height];
        var dc = ShellImage.CreateCompatibleDC(0);
        try
        {
            if (ShellImage.GetDIBits(dc, bitmap, 0, (uint)info.Height, pixels, ref header, ShellImage.DIB_RGB_COLORS) == 0)
                return null;
        }
        finally
        {
            ShellImage.DeleteDC(dc);
        }

        // シェルの返すアイコンは、透明度を掛けた色(premultiplied)で入っている
        var image = BitmapSource.Create(info.Width, info.Height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        image.Freeze();
        return image;
    }

    /// <summary>
    /// 既定のブラウザの実行ファイルを探す。
    /// </summary>
    /// <returns>実行ファイルのパス。見つからないときは <see langword="null"/>。</returns>
    private static string? FindBrowser()
    {
        var buffer = new char[1024];
        var length = (uint)buffer.Length;
        return ShellImage.AssocQueryStringW(0, ShellImage.ASSOCSTR_EXECUTABLE, "http", "open", buffer, ref length) < 0 || length <= 1
            ? null
            : new string(buffer, 0, (int)length - 1);
    }

    /// <summary>
    /// 保存したアイコンを読む。読めないときはファイルを消す。
    /// </summary>
    /// <param name="file">PNG のファイル。</param>
    /// <param name="image">読んだ画像。読めないときは <see langword="null"/>。</param>
    /// <returns>読めたら <see langword="true"/>。</returns>
    private bool TryReadPng(string file, [NotNullWhen(true)] out BitmapSource? image)
    {
        try
        {
            image = ReadPng(file);
            return true;
        }
        catch (Exception ex)
        {
            // 壊れたファイルは消し、シェルから取り出し直す
            _logger.LogWarning(ex, "保存したアイコンを読めないため、取り出し直します。{File}", file);
            image = null;
            try
            {
                File.Delete(file);
            }
            catch (Exception deleteError) when (deleteError is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(deleteError, "読めないアイコンのファイルを消せませんでした。{File}", file);
            }

            return false;
        }
    }

    /// <summary>
    /// PNG のファイルを読む。
    /// </summary>
    /// <param name="file">ファイル。</param>
    /// <returns>画像。</returns>
    private static BitmapSource ReadPng(string file)
    {
        using var stream = File.OpenRead(file);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    /// <summary>
    /// アイコンを PNG で保存する。保存できなかったときはログに残すだけにする。
    /// </summary>
    /// <param name="file">保存先。</param>
    /// <param name="image">画像。</param>
    private void TryWritePng(string file, BitmapSource image)
    {
        try
        {
            WritePng(file, image);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // 保存できなくても、取り出した絵はそのまま使う
            _logger.LogWarning(ex, "アイコンを保存できませんでした。{File}", file);
        }
    }

    /// <summary>
    /// アイコンを PNG で保存する。ほかの処理と重ならないよう、一時ファイルに書いてから置き換える。
    /// </summary>
    /// <param name="file">保存先。</param>
    /// <param name="image">画像。</param>
    private static void WritePng(string file, BitmapSource image)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var stream = File.Create(temporary))
            encoder.Save(stream);
        File.Move(temporary, file, overwrite: true);
    }

    /// <summary>
    /// キーから、キャッシュのファイル名を作る。パスに使えない文字を避けるため、ハッシュにする。
    /// </summary>
    /// <param name="key">キー。</param>
    /// <returns>ファイル名。</returns>
    private static string ToFileName(string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToUpperInvariant())), 0, 16) + ".png";
}
