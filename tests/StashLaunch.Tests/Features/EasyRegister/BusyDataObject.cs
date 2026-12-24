using System.Windows;

namespace StashLaunch.Tests.Features.EasyRegister;

/// <summary>
/// 形式はあるのに中身を取れない <see cref="IDataObject"/>。ほかのアプリがクリップボードを開いているときの代わり。
/// </summary>
/// <param name="format">あることにする形式。</param>
/// <param name="converted">自動変換を許したときに返す中身。</param>
/// <param name="text">文字列。これは取れる。</param>
public sealed class BusyDataObject(string format, object? converted = null, string? text = null) : IDataObject
{
    /// <summary>自動変換した中身を返す。</summary>
    /// <param name="value">形式。</param>
    /// <returns>決めた形式なら、自動変換した中身。</returns>
    public object? GetData(string value) => GetData(value, autoConvert: true);

    /// <summary>中身は取れない。</summary>
    /// <param name="format">形式。</param>
    /// <returns>常に <see langword="null"/>。</returns>
    public object? GetData(Type format) => null;

    /// <summary>自動変換を許したときだけ、中身を返す。</summary>
    /// <param name="value">形式。</param>
    /// <param name="autoConvert">変換するかどうか。</param>
    /// <returns>決めた形式で、変換を許すなら、自動変換した中身。文字列なら、その文字列。</returns>
    public object? GetData(string value, bool autoConvert) => value == format ? (autoConvert ? converted : null) : value == DataFormats.UnicodeText ? text : null;

    /// <summary>形式があるかを返す。</summary>
    /// <param name="value">形式。</param>
    /// <returns>決めた形式なら <see langword="true"/>。</returns>
    public bool GetDataPresent(string value) => GetDataPresent(value, autoConvert: true);

    /// <summary>形式があるかを返す。</summary>
    /// <param name="value">形式。</param>
    /// <returns>常に <see langword="false"/>。</returns>
    public bool GetDataPresent(Type value) => false;

    /// <summary>形式があるかを返す。</summary>
    /// <param name="value">形式。</param>
    /// <param name="autoConvert">変換するかどうか。</param>
    /// <returns>決めた形式か、文字列があるときの文字列なら <see langword="true"/>。</returns>
    public bool GetDataPresent(string value, bool autoConvert) => value == format || (text is not null && value == DataFormats.UnicodeText);

    /// <summary>ある形式を返す。</summary>
    /// <returns>決めた形式。</returns>
    public string[] GetFormats() => [format];

    /// <summary>ある形式を返す。</summary>
    /// <param name="autoConvert">変換するかどうか。</param>
    /// <returns>決めた形式。</returns>
    public string[] GetFormats(bool autoConvert) => [format];

    /// <summary>使わない。</summary>
    /// <param name="data">データ。</param>
    public void SetData(object? data) => throw new NotSupportedException();

    /// <summary>使わない。</summary>
    /// <param name="format">形式。</param>
    /// <param name="data">データ。</param>
    public void SetData(string format, object? data) => throw new NotSupportedException();

    /// <summary>使わない。</summary>
    /// <param name="format">形式。</param>
    /// <param name="data">データ。</param>
    public void SetData(Type format, object? data) => throw new NotSupportedException();

    /// <summary>使わない。</summary>
    /// <param name="format">形式。</param>
    /// <param name="data">データ。</param>
    /// <param name="autoConvert">変換するかどうか。</param>
    public void SetData(string format, object? data, bool autoConvert) => throw new NotSupportedException();
}
