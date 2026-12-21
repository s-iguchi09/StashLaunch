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
    /// フォルダを中身ごと消す。
    /// </summary>
    public void Dispose() => Directory.Delete(Path, recursive: true);
}
