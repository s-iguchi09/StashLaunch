using StashLaunch.Shell;
using System.Windows;

namespace StashLaunch;

/// <summary>
/// アプリケーションの起動と終了。処理は <see cref="ShellHost"/> に任せる。
/// </summary>
public partial class App : Application
{
    /// <summary>始めた常駐。2つ目の起動では作らない。</summary>
    private ShellHost? _shell;

    /// <summary>
    /// 起動時の処理。常駐を始め、2つ目の起動なら終わる。
    /// </summary>
    /// <param name="e">起動イベントの引数。</param>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _shell = ShellHost.Start(this, e.Args);
        if (_shell is null)
            Shutdown();
    }

    /// <summary>
    /// 終了時の処理。常駐を終える。
    /// </summary>
    /// <param name="e">終了イベントの引数。</param>
    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        base.OnExit(e);
    }
}
