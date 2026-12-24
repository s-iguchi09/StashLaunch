using System.Text.Json;
using System.Text.Json.Serialization;

namespace StashLaunch.Features.Settings;

/// <summary>
/// 列挙型を名前の文字列で読み書きする。知らない名前や数値が書かれていたら、その項目だけ既定値にする。
/// 手で書き間違えた 1 項目のために、ほかの設定まで既定値に戻さないため。
/// </summary>
public sealed class LenientEnumConverterFactory : JsonConverterFactory
{
    /// <summary>
    /// 列挙型なら変換できる。
    /// </summary>
    /// <param name="typeToConvert">型。</param>
    /// <returns>列挙型なら <see langword="true"/>。</returns>
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    /// <summary>
    /// 型に合う変換を作る。
    /// </summary>
    /// <param name="typeToConvert">列挙型。</param>
    /// <param name="options">JSON の読み書きの方法。</param>
    /// <returns>変換。</returns>
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(LenientEnumConverter<>).MakeGenericType(typeToConvert))!;

    /// <summary>
    /// 1 つの列挙型の変換。
    /// </summary>
    /// <typeparam name="TEnum">列挙型。</typeparam>
    private sealed class LenientEnumConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        /// <summary>
        /// 名前を大文字と小文字を区別せずに読む。読めなければ既定値(最初の値)にする。
        /// </summary>
        /// <param name="reader">読み取り位置。</param>
        /// <param name="typeToConvert">列挙型。</param>
        /// <param name="options">JSON の読み書きの方法。</param>
        /// <returns>値。</returns>
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String
                && Enum.TryParse<TEnum>(reader.GetString(), ignoreCase: true, out var value)
                && Enum.IsDefined(value)
                && !int.TryParse(reader.GetString(), out _))
            {
                return value;
            }

            reader.Skip();
            return default;
        }

        /// <summary>
        /// 名前を、先頭を小文字にした文字列で書く。
        /// </summary>
        /// <param name="writer">書き込み先。</param>
        /// <param name="value">値。</param>
        /// <param name="options">JSON の読み書きの方法。</param>
        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            var name = value.ToString();
            writer.WriteStringValue(char.ToLowerInvariant(name[0]) + name[1..]);
        }
    }
}
