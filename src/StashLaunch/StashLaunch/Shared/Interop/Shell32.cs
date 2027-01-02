using System.Runtime.InteropServices;

namespace StashLaunch.Shared.Interop;

/// <summary>
/// shell32.dll の関数。
/// </summary>
internal static class Shell32
{
    /// <summary>SHQueryUserNotificationState: 画面のロックやスクリーンセーバーなどで、利用者が操作していない。</summary>
    public const int QUNS_NOT_PRESENT = 1;

    /// <summary>SHQueryUserNotificationState: 全画面のアプリを使っている。</summary>
    public const int QUNS_BUSY = 2;

    /// <summary>SHQueryUserNotificationState: 全画面の Direct3D のアプリを使っている。</summary>
    public const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;

    /// <summary>SHQueryUserNotificationState: 発表の設定にしている。</summary>
    public const int QUNS_PRESENTATION_MODE = 4;

    /// <summary>お知らせを出してよい状態かを調べる。全画面のアプリを使っているかが分かる。</summary>
    [DllImport("shell32.dll")]
    public static extern int SHQueryUserNotificationState(out int state);

    /// <summary>アイコンを足す。</summary>
    public const uint NIM_ADD = 0;

    /// <summary>アイコンを変える。</summary>
    public const uint NIM_MODIFY = 1;

    /// <summary>アイコンを消す。</summary>
    public const uint NIM_DELETE = 2;

    /// <summary>通知の形式の版を決める。</summary>
    public const uint NIM_SETVERSION = 4;

    /// <summary>メッセージの番号が有効。</summary>
    public const uint NIF_MESSAGE = 0x01;

    /// <summary>アイコンが有効。</summary>
    public const uint NIF_ICON = 0x02;

    /// <summary>ツールチップが有効。</summary>
    public const uint NIF_TIP = 0x04;

    /// <summary>お知らせが有効。</summary>
    public const uint NIF_INFO = 0x10;

    /// <summary>標準のツールチップを出す。</summary>
    public const uint NIF_SHOWTIP = 0x80;

    /// <summary>NOTIFYICONDATA: BalloonIcon のアイコンを付けたお知らせ。</summary>
    public const uint NIIF_USER = 0x04;

    /// <summary>NOTIFYICONDATA: お知らせのアイコンを大きいサイズで出す。</summary>
    public const uint NIIF_LARGE_ICON = 0x20;

    /// <summary>通知の形式の版。</summary>
    public const uint NOTIFYICON_VERSION_4 = 4;

    /// <summary>マウスでアイコンを選んだ通知。</summary>
    public const int NIN_SELECT = 0x0400;

    /// <summary>キーボードでアイコンを選んだ通知。</summary>
    public const int NIN_KEYSELECT = 0x0401;

    /// <summary>トレイのアイコンを操作する。</summary>
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);
}

/// <summary>
/// トレイのアイコンの情報。
/// </summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct NotifyIconData
{
    /// <summary>この構造体の大きさ。</summary>
    public int Size;

    /// <summary>通知を受け取るウィンドウ。</summary>
    public nint Window;

    /// <summary>アイコンの番号。</summary>
    public uint Id;

    /// <summary>有効な項目。</summary>
    public uint Flags;

    /// <summary>通知に使うメッセージの番号。</summary>
    public uint CallbackMessage;

    /// <summary>アイコン。</summary>
    public nint Icon;

    /// <summary>ツールチップ。</summary>
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
    public string Tip;

    /// <summary>状態。</summary>
    public uint State;

    /// <summary>変更する状態。</summary>
    public uint StateMask;

    /// <summary>お知らせの本文。</summary>
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
    public string Info;

    /// <summary>通知の形式の版。</summary>
    public uint Version;

    /// <summary>お知らせの見出し。</summary>
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
    public string InfoTitle;

    /// <summary>お知らせの種類。</summary>
    public uint InfoFlags;

    /// <summary>アイコンの識別子。</summary>
    public Guid ItemGuid;

    /// <summary>お知らせに使うアイコン。</summary>
    public nint BalloonIcon;
}
