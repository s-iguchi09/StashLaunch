using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 「StashLaunch に追加」の子の項目。選んだ項目のパスを、このタブに入れるよう本体へ送る。
/// </summary>
/// <param name="tab">入れるタブ。</param>
[GeneratedComClass]
internal partial class StashTabCommand(TabEntry tab) : IExplorerCommand
{
    /// <summary>成功。</summary>
    private const int S_OK = 0;

    /// <summary>実装していない。</summary>
    private const int E_NOTIMPL = unchecked((int)0x80004001);

    /// <summary>
    /// タブの名前を返す。メニューは「&」を次の文字がアクセスキーである印と見て消すので、重ねて文字として出す。
    /// </summary>
    public int GetTitle(nint items, out nint title)
    {
        title = Marshal.StringToCoTaskMemUni(tab.Name.Replace("&", "&&"));
        return S_OK;
    }

    /// <summary>
    /// 項目のアイコンを返す。アイコンは出さない。
    /// </summary>
    public int GetIcon(nint items, out nint icon)
    {
        icon = 0;
        return E_NOTIMPL;
    }

    /// <summary>
    /// 項目の説明を返す。説明は出さない。
    /// </summary>
    public int GetToolTip(nint items, out nint toolTip)
    {
        toolTip = 0;
        return E_NOTIMPL;
    }

    /// <summary>
    /// 項目を識別する GUID を返す。タブごとの GUID は無い。
    /// </summary>
    public int GetCanonicalName(out Guid name)
    {
        name = Guid.Empty;
        return E_NOTIMPL;
    }

    /// <summary>
    /// 項目の状態を返す。いつも有効にする。
    /// </summary>
    public int GetState(nint items, int isSlowAllowed, out int state)
    {
        state = 0;
        return S_OK;
    }

    /// <summary>
    /// 項目の種類を返す。子を持たない普通の項目にする。
    /// </summary>
    public int GetFlags(out int flags)
    {
        flags = 0;
        return S_OK;
    }

    /// <summary>
    /// 子の項目を返す。子の項目は持たない。
    /// </summary>
    public int EnumSubCommands(out nint commands)
    {
        commands = 0;
        return E_NOTIMPL;
    }

    /// <summary>
    /// 選んだ項目のパスを本体へ送る。
    /// </summary>
    public int Invoke(nint items, nint bindContext) => PathSender.Send(items, tab.Id);
}
