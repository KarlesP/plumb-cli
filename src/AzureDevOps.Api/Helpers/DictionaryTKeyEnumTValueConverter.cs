namespace Plumb.AzureDevOps.Api.Helpers;

using System.Text.Json;
using System.Text.Json.Serialization;

public class EnumToStringJsonConverter<TEnum> : JsonConverter<TEnum>
  where TEnum : struct, Enum
{
  private readonly Dictionary<TEnum, string> enumToStringMapper;
  private readonly Dictionary<string, TEnum> stringToEnumMapper;
  private readonly TEnum fallback;

  public EnumToStringJsonConverter(Dictionary<TEnum, string> mapper, TEnum fallback)
  {
    enumToStringMapper = mapper;
    stringToEnumMapper = mapper
      .ToDictionary(x => x.Value, x => x.Key);
    this.fallback = fallback;
  }

  public override TEnum Read(
    ref Utf8JsonReader reader,
    Type typeToConvert,
    JsonSerializerOptions options)
  {
    if (typeToConvert != typeof(TEnum))
    {
      // Console.Write($"FOO! Wrong types : {typeToConvert}, {typeof(TEnum)}");
    }

    var value = reader.GetString() ?? string.Empty;
    if (stringToEnumMapper.ContainsKey(value))
    {
      return stringToEnumMapper[value];
    }

    // Console.WriteLine($"Unsupported value detected! {value}");
    return fallback;
  }

  public override void Write(
    Utf8JsonWriter writer,
    TEnum value,
    JsonSerializerOptions options)
  {
    if (enumToStringMapper.ContainsKey(value))
    {
      writer.WriteStringValue(enumToStringMapper[value]);
    }

    // Console.WriteLine($"Unsupported enum value detected! {value}");
  }
}
