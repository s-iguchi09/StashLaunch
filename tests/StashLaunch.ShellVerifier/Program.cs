using System.IO;
using System.Windows;

namespace StashLaunch.ShellVerifier;

/// <summary>
/// 常駐シェルの検証の入口。実際にキーとマウスを操作するため、実行前に利用者の了承を取ること。
/// 使い方: StashLaunch.ShellVerifier.exe [StashLaunch.exe のパス] [結果を書くフォルダ]
/// </summary>
internal static class Program
{
    /// <summary>
    /// 検証ウィンドウを開いて検証を始める。
    /// </summary>
    /// <param name="args">本体のパスと、結果を書くフォルダ。</param>
    /// <returns>終了コード。引数が足りなければ 2。</returns>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 2 || !File.Exists(args[0]))
            return 2;

        var window = new VerifierWindow(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]));
        return new Application().Run(window);
    }
}
