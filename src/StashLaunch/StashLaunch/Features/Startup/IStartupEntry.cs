namespace StashLaunch.Features.Startup;

/// <summary>
/// サインインしたときに Windows が始めるコマンドの、StashLaunch の分の登録。
/// </summary>
public interface IStartupEntry
{
    /// <summary>利用者が Windows の「スタートアップ アプリ」で、始めないようにしているかどうか。</summary>
    bool IsBlocked { get; }

    /// <summary>
    /// 登録しているコマンドを読む。
    /// </summary>
    /// <returns>コマンド。登録していなければ <see langword="null"/>。</returns>
    string? Read();

    /// <summary>
    /// コマンドを登録する。前の登録は置き換える。
    /// </summary>
    /// <param name="command">コマンド。</param>
    void Write(string command);

    /// <summary>
    /// 登録を消す。登録していなければ何もしない。
    /// </summary>
    void Delete();
}
