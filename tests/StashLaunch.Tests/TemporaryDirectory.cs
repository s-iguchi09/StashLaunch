using System.IO;

namespace StashLaunch.Tests;

/// <summary>
/// テストの間だけ使うフォルダ。
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    /// <summary>フォルダの絶対パス。</summary>
    public string Path { get; } = Directory.CreateTempSubdirectory("StashLaunch.Tests-").FullName;

    /// <summary>
    /// フォルダを中身ごと消す。裏で動いている読み取りがファイルを開いていることがあるので、閉じるまで少し待つ。
    /// </summary>
    public void Dispose()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 40)
            {
                Thread.Sleep(50);
            }
        }
    }
}
