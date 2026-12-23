using Microsoft.Win32;
using System.Windows;

namespace StashLaunch.Features.Settings;

/// <summary>
/// フォルダを選ぶダイアログを、設定の窓を親にして出す。
/// </summary>
public sealed class FolderPickerService : IFolderPicker
{
    /// <summary>
    /// フォルダを選ばせる。
    /// </summary>
    /// <returns>選んだフォルダ。選ばなければ <see langword="null"/>。</returns>
    public string? Pick()
    {
        var dialog = new OpenFolderDialog { Title = "検索の対象にするフォルダ" };
        var owner = Application.Current?.Windows.OfType<SettingsWindow>().FirstOrDefault();
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }
}
