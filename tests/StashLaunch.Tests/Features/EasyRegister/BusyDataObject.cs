using System.Windows;

namespace StashLaunch.Tests.Features.EasyRegister;

/// <summary>
/// 形式はあるのに中身を取れない <see cref="IDataObject"/>。ほかのアプリがクリップボードを開いているときの代わり。
/// </summary>
/// <param name="format">あることにする形式。</param>
public sealed class BusyDataObject(string format) : IDataObject
{
    /// <summary>中身は取れない。</summary>
    /// <param name="format">形式。</param>
    /// <returns>常に <see langword="null"/>。</returns>
    public object? GetData(string format) => null;

    /// <summary>中身は取れない。</summary>
    /// <param name="format">形式。</param>
    /// <returns>常に <see langword="null"/>。</returns>
    public object? GetData(Type format) => null;

    /// <summary>中身は取れない。</summary>
    /// <param name="format">形式。</param>
    /// <param name="autoConvert">変換するかどうか。</param>
    /// <returns>常に <see langword="null"/>。</returns>
    public object? GetData(string format, bool autoConvert) => null;

    /// <summary>形式があるかを返す。</summary>
    /// <param name="value">形式。</param>
    /// <returns>決めた形式なら <see langword="true"/>。</returns>
    public bool GetDataPresent(string value) => value == format;

    /// <summary>形式があるかを返す。</summary>
    /// <param name="value">形式。</param>
    /// <returns>常に <see langword="false"/>。</returns>
    public bool GetDataPresent(Type value) => false;

    /// <summary>形式があるかを返す。</summary>
    /// <param name="value">形式。</param>
    /// <param name="autoConvert">変換するかどうか。</param>
    /// <returns>決めた形式なら <see langword="true"/>。</returns>
    public bool GetDataPresent(string value, bool autoConvert) => value == format;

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
