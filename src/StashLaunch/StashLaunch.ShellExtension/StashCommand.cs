using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 右クリックメニューの「StashLaunch に追加」。タブが 2 つ以上あれば、入れるタブを子の項目に並べる。
/// タブが 1 つだけか、タブの一覧が無ければ、子の項目を出さず、選んだらすぐ最初のタブに入れる。
/// </summary>
[GeneratedComClass]
internal partial class StashCommand : IExplorerCommand
{
    /// <summary>成功。</summary>
    private const int S_OK = 0;

    /// <summary>実装していない。</summary>
    private const int E_NOTIMPL = unchecked((int)0x80004001);

    /// <summary>
    /// メニューに出す項目名を返す。
    /// </summary>
    public int GetTitle(nint items, out nint title)
    {
        title = Marshal.StringToCoTaskMemUni("StashLaunch に追加");
        return S_OK;
    }

    /// <summary>
    /// 項目のアイコンを返す。アイコンは出さない。
    /// </summary>
    public int GetIcon(nint items, out nint icon)
    {
        icon = Marshal.StringToCoTaskMemUni(@"%SystemRoot%\System32\imageres.dll,-5");
        return S_OK;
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
    /// 項目を識別する GUID を返す。
    /// </summary>
    public int GetCanonicalName(out Guid name)
    {
        name = DllExports.CommandClassId;
        return S_OK;
    }

    /// <summary>
    /// 項目の状態を返す。本体の設定で隠すことにしていれば隠し、それ以外は有効にする。
    /// </summary>
    /// <remarks>
    /// エクスプローラーはメニューを出すたびに呼ぶので、印のファイルがあるかを見るだけにする。
    /// </remarks>
    public int GetState(nint items, int isSlowAllowed, out int state)
    {
        state = IsHidden() ? ECS_HIDDEN : ECS_ENABLED;
        return S_OK;
    }

    /// <summary>
    /// 本体の設定で、項目を隠すことにしているかを返す。確かめられなければ出す。
    /// </summary>
    /// <returns>隠すなら <see langword="true"/>。</returns>
    private static bool IsHidden()
    {
        try
        {
            return File.Exists(RegisterProtocol.GetHiddenMarkerPath());
        }
        catch (Exception)
        {
            // エクスプローラーのプロセスを落とさないよう、例外は外へ出さない
            return false;
        }
    }

    /// <summary>EXPCMDSTATE: 有効。</summary>
    private const int ECS_ENABLED = 0;

    /// <summary>EXPCMDSTATE: 隠す。(0x1 は ECS_DISABLED で、押せない状態で表示される)</summary>
    private const int ECS_HIDDEN = 0x2;

    /// <summary>EXPCMDFLAGS: 子の項目を持つ。</summary>
    private const int ECF_HASSUBCOMMANDS = 0x1;

    /// <summary>
    /// 項目の種類を返す。並べるタブが 2 つ以上あれば、子の項目を持つとする。
    /// </summary>
    public int GetFlags(out int flags)
    {
        flags = TabListFile.Read().Count > 1 ? ECF_HASSUBCOMMANDS : 0;
        return S_OK;
    }

    /// <summary>
    /// 子の項目として、入れるタブを並び順に返す。
    /// </summary>
    public int EnumSubCommands(out nint commands)
    {
        commands = 0;
        try
        {
            var tabs = TabListFile.Read();
            return tabs.Count <= 1
                ? E_NOTIMPL
                : DllExports.QueryInterface(new StashTabCommandEnumerator(tabs), typeof(IEnumExplorerCommand).GUID, out commands);
        }
        catch (Exception ex)
        {
            // 例外をエクスプローラー側へ漏らさない
            return ex.HResult;
        }
    }

    /// <summary>
    /// 選んだ項目のパスを本体へ送り、最初のタブに入れる。子の項目を並べたときは、エクスプローラーは子のほうを呼ぶ。
    /// </summary>
    public int Invoke(nint items, nint bindContext) => PathSender.Send(items, tabId: null);
}
