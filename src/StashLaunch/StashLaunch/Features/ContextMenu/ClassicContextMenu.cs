using Microsoft.Win32;
using System.IO;

namespace StashLaunch.Features.ContextMenu;

/// <summary>
/// 「その他のオプションを確認」で開く従来の右クリックメニューへの、レジストリでの登録。
/// </summary>
/// <remarks>
/// 利用者ごとの登録なので、開発者モードも管理者の権限も要らない。Windows 11 の最初のメニューには出ない。
/// </remarks>
/// <param name="directory">右クリックメニューの DLL を置いたフォルダ(本体のフォルダ)。</param>
/// <param name="currentUser">利用者ごとの設定を置くキー。</param>
public sealed class ClassicContextMenu(string directory, RegistryKey currentUser)
{
    /// <summary>右クリックメニューの DLL のファイル名。</summary>
    public const string DllName = "StashLaunch.ShellExtension.dll";

    /// <summary>項目を作るクラスの ID。DllExports.CommandClassId と同じ値にする。</summary>
    internal const string ClassId = "{551B9DE0-7EB7-4F38-90CF-112870800F28}";

    /// <summary>クラスを登録するキー。</summary>
    private const string ClassKey = @"Software\Classes\CLSID\" + ClassId;

    /// <summary>項目を登録するキー。ファイルとフォルダの両方に出す。</summary>
    private const string VerbKey = @"Software\Classes\AllFilesystemObjects\shell\StashLaunch";

    /// <summary>項目のキーで、項目を作るクラスを指す値の名前。</summary>
    private const string HandlerValue = "ExplorerCommandHandler";

    /// <summary>クラスのキーで、パッケージの登録を Windows に断られた版を覚えておく値の名前。</summary>
    private const string RefusedVersionValue = "RefusedPackageVersion";

    /// <summary>登録する DLL の絶対パス。</summary>
    private readonly string _dllPath = Path.Combine(directory, DllName);

    /// <summary>
    /// このフォルダの DLL を登録しているかを返す。
    /// </summary>
    /// <returns>登録していれば <see langword="true"/>。</returns>
    public bool IsRegistered() => string.Equals(ReadDllPath(), _dllPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// まだあるほかのフォルダの DLL を登録しているかを返す。
    /// </summary>
    /// <returns>登録していれば <see langword="true"/>。</returns>
    public bool IsRegisteredElsewhere() => ReadDllPath() is { } path && !IsRegistered() && !IsGone(path);

    /// <summary>
    /// 登録してある DLL のフォルダが、もう無いかを返す。
    /// </summary>
    /// <returns>登録があり、そのフォルダが無くなっていれば <see langword="true"/>。</returns>
    public bool IsOrphaned() => ReadDllPath() is { } path && IsGone(path);

    /// <summary>
    /// このフォルダの DLL を登録する。前の登録は置き換える。ほかのフォルダの登録を置き換えるときは、断られた記録も忘れる。
    /// </summary>
    public void Register()
    {
        using (var server = currentUser.CreateSubKey(ClassKey + @"\InprocServer32"))
        {
            // 断られた理由は置き場所にあるかもしれないので、このフォルダでは改めて試せるようにする
            if (!string.Equals(server.GetValue(null) as string, _dllPath, StringComparison.OrdinalIgnoreCase))
            {
                using var root = currentUser.CreateSubKey(ClassKey);
                root.DeleteValue(RefusedVersionValue, throwOnMissingValue: false);
            }

            server.SetValue(null, _dllPath);
            server.SetValue("ThreadingModel", "Apartment");
        }

        using var verb = currentUser.CreateSubKey(VerbKey);
        // 選んだ数が多くても項目を出し、まとめて 1 回で受け取る
        verb.SetValue("MultiSelectModel", "Player");

        // この値が無いと項目は出ない。登録できているかをこの値で見分けるので、最後に書く
        verb.SetValue(HandlerValue, ClassId);
    }

    /// <summary>
    /// パッケージの登録を Windows に断られた版を覚える。同じ版で、起動するたびに試し直さないために使う。登録を外すと忘れる。
    /// </summary>
    /// <param name="version">断られた版。</param>
    public void SetRefusedVersion(Version version)
    {
        using var server = currentUser.CreateSubKey(ClassKey);
        server.SetValue(RefusedVersionValue, version.ToString());
    }

    /// <summary>
    /// その版で、パッケージの登録を Windows に断られたかを返す。
    /// </summary>
    /// <param name="version">版。</param>
    /// <returns>断られていれば <see langword="true"/>。</returns>
    public bool IsRefused(Version version)
    {
        using var server = currentUser.OpenSubKey(ClassKey);
        return server?.GetValue(RefusedVersionValue) as string == version.ToString();
    }

    /// <summary>
    /// 登録を外す。まだあるほかのフォルダの登録は残す。登録が無ければ何もしない。
    /// </summary>
    public void Unregister()
    {
        if (!IsRegisteredElsewhere())
            Remove();
    }

    /// <summary>
    /// どのフォルダの登録でも外す。登録が無ければ何もしない。
    /// </summary>
    public void Remove()
    {
        // 項目を先に外し、途中で失敗しても、動かない項目がメニューに残らないようにする
        currentUser.DeleteSubKeyTree(VerbKey, throwOnMissingSubKey: false);
        currentUser.DeleteSubKeyTree(ClassKey, throwOnMissingSubKey: false);
    }

    /// <summary>
    /// 登録してある DLL のパスを読む。
    /// </summary>
    /// <returns>パス。登録が無いか、途中で止まって項目が出ない状態なら <see langword="null"/>。</returns>
    private string? ReadDllPath()
    {
        using var verb = currentUser.OpenSubKey(VerbKey);
        using var server = currentUser.OpenSubKey(ClassKey + @"\InprocServer32");
        return string.Equals(verb?.GetValue(HandlerValue) as string, ClassId, StringComparison.OrdinalIgnoreCase)
            ? server?.GetValue(null) as string
            : null;
    }

    /// <summary>
    /// DLL のフォルダが、無くなったとはっきりわかるかを調べる。
    /// </summary>
    /// <param name="path">DLL のパス。</param>
    /// <returns>無くなっていれば <see langword="true"/>。</returns>
    private static bool IsGone(string path) =>
        Path.GetDirectoryName(path) is not { Length: > 0 } parent || ContextMenuPackage.IsDirectoryGone(parent);
}
