using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace StashLaunch.ShellExtension;

/// <summary>
/// COM オブジェクトを作る工場。
/// </summary>
[GeneratedComInterface, Guid("00000001-0000-0000-C000-000000000046")]
internal partial interface IClassFactory
{
    /// <summary>オブジェクトを作る。</summary>
    [PreserveSig]
    int CreateInstance(nint outer, in Guid interfaceId, out nint instance);

    /// <summary>工場をメモリに残すかどうかを決める。</summary>
    [PreserveSig]
    int LockServer(int isLocked);
}

/// <summary>
/// エクスプローラーのメニュー項目。
/// </summary>
[GeneratedComInterface, Guid("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9")]
internal partial interface IExplorerCommand
{
    /// <summary>項目の名前を返す。</summary>
    [PreserveSig]
    int GetTitle(nint items, out nint title);

    /// <summary>アイコンの場所を返す。</summary>
    [PreserveSig]
    int GetIcon(nint items, out nint icon);

    /// <summary>ツールチップを返す。</summary>
    [PreserveSig]
    int GetToolTip(nint items, out nint toolTip);

    /// <summary>項目の識別子を返す。</summary>
    [PreserveSig]
    int GetCanonicalName(out Guid name);

    /// <summary>有効、無効などの状態を返す。</summary>
    [PreserveSig]
    int GetState(nint items, int isSlowAllowed, out int state);

    /// <summary>項目が選ばれたときの処理。</summary>
    [PreserveSig]
    int Invoke(nint items, nint bindContext);

    /// <summary>項目の種類を返す。</summary>
    [PreserveSig]
    int GetFlags(out int flags);

    /// <summary>子の項目を返す。</summary>
    [PreserveSig]
    int EnumSubCommands(out nint commands);
}

/// <summary>
/// 子のメニュー項目の一覧。
/// </summary>
[GeneratedComInterface, Guid("a88826f8-186f-4987-aade-ea0cef8fbfe8")]
internal unsafe partial interface IEnumExplorerCommand
{
    /// <summary>次の項目を返す。</summary>
    [PreserveSig]
    int Next(uint count, nint* commands, uint* fetched);

    /// <summary>項目を飛ばす。</summary>
    [PreserveSig]
    int Skip(uint count);

    /// <summary>最初の項目に戻す。</summary>
    [PreserveSig]
    int Reset();

    /// <summary>写しを作る。</summary>
    [PreserveSig]
    int Clone(out nint copy);
}

/// <summary>
/// エクスプローラーで選択中の項目の一覧。
/// </summary>
[GeneratedComInterface, Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
internal partial interface IShellItemArray
{
    /// <summary>使わない。メソッドの並びを合わせるために書く。</summary>
    [PreserveSig]
    int BindToHandler(nint bindContext, in Guid handlerId, in Guid interfaceId, out nint handler);

    /// <summary>使わない。メソッドの並びを合わせるために書く。</summary>
    [PreserveSig]
    int GetPropertyStore(int flags, in Guid interfaceId, out nint store);

    /// <summary>使わない。メソッドの並びを合わせるために書く。</summary>
    [PreserveSig]
    int GetPropertyDescriptionList(nint key, in Guid interfaceId, out nint list);

    /// <summary>使わない。メソッドの並びを合わせるために書く。</summary>
    [PreserveSig]
    int GetAttributes(int flags, uint mask, out uint attributes);

    /// <summary>項目の数を返す。</summary>
    [PreserveSig]
    int GetCount(out uint count);

    /// <summary>指定した番号の項目を返す。</summary>
    [PreserveSig]
    int GetItemAt(uint index, out IShellItem item);
}

/// <summary>
/// エクスプローラーの1つの項目。
/// </summary>
[GeneratedComInterface, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    /// <summary>使わない。メソッドの並びを合わせるために書く。</summary>
    [PreserveSig]
    int BindToHandler(nint bindContext, in Guid handlerId, in Guid interfaceId, out nint handler);

    /// <summary>使わない。メソッドの並びを合わせるために書く。</summary>
    [PreserveSig]
    int GetParent(out nint parent);

    /// <summary>指定した形式の名前を返す。</summary>
    [PreserveSig]
    int GetDisplayName(uint nameType, out nint name);
}
