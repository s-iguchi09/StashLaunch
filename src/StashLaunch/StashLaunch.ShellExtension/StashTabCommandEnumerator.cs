using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// 「StashLaunch に追加」の子の項目を、並び順に返す。
/// </summary>
/// <param name="tabs">並べるタブ。</param>
[GeneratedComClass]
internal unsafe partial class StashTabCommandEnumerator(IReadOnlyList<TabEntry> tabs) : IEnumExplorerCommand
{
    /// <summary>成功。</summary>
    private const int S_OK = 0;

    /// <summary>求められた数だけは返せなかった。</summary>
    private const int S_FALSE = 1;

    /// <summary>実装していない。</summary>
    private const int E_NOTIMPL = unchecked((int)0x80004001);

    /// <summary>次に返すタブの番号。</summary>
    private int _index;

    /// <summary>
    /// 次の項目を返す。
    /// </summary>
    public int Next(uint count, nint* commands, uint* fetched)
    {
        uint returned = 0;
        while (returned < count && _index < tabs.Count)
        {
            var hr = DllExports.QueryInterface(new StashTabCommand(tabs[_index]), typeof(IExplorerCommand).GUID, out commands[returned]);
            if (hr != S_OK)
                break;
            _index++;
            returned++;
        }

        if (fetched != null)
            *fetched = returned;
        return returned == count ? S_OK : S_FALSE;
    }

    /// <summary>
    /// 項目を飛ばす。
    /// </summary>
    public int Skip(uint count)
    {
        var skipped = Math.Min(count, (uint)(tabs.Count - _index));
        _index += (int)skipped;
        return skipped == count ? S_OK : S_FALSE;
    }

    /// <summary>
    /// 最初の項目に戻す。
    /// </summary>
    public int Reset()
    {
        _index = 0;
        return S_OK;
    }

    /// <summary>
    /// 写しを作る。対応していない。
    /// </summary>
    public int Clone(out nint copy)
    {
        copy = 0;
        return E_NOTIMPL;
    }
}
