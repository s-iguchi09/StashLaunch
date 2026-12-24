using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// プロセス、ドライブ、リンクの情報を調べる Windows の機能。
/// </summary>
internal static class Kernel32
{
    /// <summary>GetCurrentPackageFullName: パッケージの環境で動いていない。</summary>
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    /// <summary>CreateFile: フォルダも開く。</summary>
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

    /// <summary>CreateFile: リンクをたどらず、リンクそのものを開く。</summary>
    private const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;

    /// <summary>DeviceIoControl: リンクの中身を読む。</summary>
    private const uint FSCTL_GET_REPARSE_POINT = 0x000900A8;

    /// <summary>リンクの種類: ジャンクションか、フォルダに割り当てたディスク。</summary>
    private const uint IO_REPARSE_TAG_MOUNT_POINT = 0xA0000003;

    /// <summary>リンクの種類: シンボリックリンク。</summary>
    private const uint IO_REPARSE_TAG_SYMLINK = 0xA000000C;

    /// <summary>リンクの中身の長さの上限。</summary>
    private const int MAXIMUM_REPARSE_DATA_BUFFER_SIZE = 16 * 1024;

    /// <summary>
    /// 今のプロセスが、パッケージの環境で動いているかを調べる。
    /// </summary>
    /// <returns>パッケージの環境で動いていれば <see langword="true"/>。</returns>
    public static bool HasPackageIdentity()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != APPMODEL_ERROR_NO_PACKAGE;
    }

    /// <summary>
    /// <c>subst</c> でフォルダを割り当てたドライブの、割り当て先を返す。割り当て先へは接続しない。
    /// </summary>
    /// <param name="drive">ドライブ(<c>C:</c> の形)。</param>
    /// <returns>割り当て先(<c>\??\C:\folder</c> の形)。フォルダを割り当てたものでなければ <see langword="null"/>。</returns>
    public static string? GetSubstTarget(string drive)
    {
        var buffer = new char[32 * 1024];
        var length = QueryDosDevice(drive, buffer, (uint)buffer.Length);
        var target = new string(buffer, 0, (int)length).Split('\0')[0];
        return target.StartsWith(@"\??\", StringComparison.Ordinal) ? target : null;
    }

    /// <summary>
    /// リンクの先を、たどらずに読む。先へは接続しない。
    /// </summary>
    /// <remarks>
    /// <see cref="FileSystemInfo.LinkTarget"/> は「\??\」を外して返し、絶対の場所と相対の場所を見分けられなくなるので、書かれたまま返す。
    /// </remarks>
    /// <param name="path">絶対パス。</param>
    /// <returns>書かれたままの先。絶対の場所なら「\??\」で始まる。リンクでないときと、読めないときは <see langword="null"/>。</returns>
    public static string? GetLinkTarget(string path)
    {
        // 長いパスも開けるようにする
        var name = path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;
        using var handle = CreateFile(name, 0, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, 0);
        var buffer = new byte[MAXIMUM_REPARSE_DATA_BUFFER_SIZE];
        if (handle.IsInvalid || !DeviceIoControl(handle, FSCTL_GET_REPARSE_POINT, 0, 0, buffer, (uint)buffer.Length, out _, 0))
            return null;

        // REPARSE_DATA_BUFFER: 種類(4)、長さ(2)、予約(2)、先の位置(2)と長さ(2)、表示名の位置(2)と長さ(2)、シンボリックリンクだけ印(4)、文字列
        int? start = BinaryPrimitives.ReadUInt32LittleEndian(buffer) switch
        {
            IO_REPARSE_TAG_MOUNT_POINT => 16,
            IO_REPARSE_TAG_SYMLINK => 20,
            _ => null,
        };
        if (start is null)
            return null;

        var offset = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(8));
        var length = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(10));
        return new string(MemoryMarshal.Cast<byte, char>(buffer.AsSpan(start.Value + offset, length)));
    }

    /// <summary>
    /// ファイルかフォルダを開く。
    /// </summary>
    /// <param name="fileName">パス。</param>
    /// <param name="desiredAccess">求める権限。0 なら、情報を調べるだけ。</param>
    /// <param name="shareMode">ほかの処理に許す操作。</param>
    /// <param name="securityAttributes">セキュリティの設定。使わない。</param>
    /// <param name="creationDisposition">開き方。</param>
    /// <param name="flagsAndAttributes">印と属性。</param>
    /// <param name="templateFile">ひな形。使わない。</param>
    /// <returns>ハンドル。</returns>
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, FileShare shareMode, nint securityAttributes, FileMode creationDisposition, uint flagsAndAttributes, nint templateFile);

    /// <summary>
    /// ファイルシステムに命令を送る。
    /// </summary>
    /// <param name="device">ハンドル。</param>
    /// <param name="ioControlCode">命令。</param>
    /// <param name="inBuffer">渡すデータ。使わない。</param>
    /// <param name="inBufferSize">渡すデータの長さ。</param>
    /// <param name="outBuffer">結果を入れる場所。</param>
    /// <param name="outBufferSize">場所の長さ。</param>
    /// <param name="bytesReturned">入れた長さ。</param>
    /// <param name="overlapped">非同期の設定。使わない。</param>
    /// <returns>成功したら <see langword="true"/>。</returns>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint ioControlCode, nint inBuffer, uint inBufferSize, [Out] byte[] outBuffer, uint outBufferSize, out uint bytesReturned, nint overlapped);

    /// <summary>
    /// MS-DOS のデバイス名の、割り当て先を返す。
    /// </summary>
    /// <param name="deviceName">デバイス名。</param>
    /// <param name="targetPath">割り当て先を入れる場所。</param>
    /// <param name="max">場所の長さ。</param>
    /// <returns>入れた長さ。失敗したら 0。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, [Out] char[] targetPath, uint max);

    /// <summary>
    /// 今のプロセスのパッケージの名前を返す。
    /// </summary>
    /// <param name="length">名前を入れる場所の長さ。戻ったときは要る長さ。</param>
    /// <param name="packageFullName">名前を入れる場所。</param>
    /// <returns>エラーの番号。</returns>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? packageFullName);
}
