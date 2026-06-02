namespace Plumb.AzureDevOps.Api;

using System.Text.Json;
using System.Text.Json.Serialization;

using Plumb.AzureDevOps.Api.Enums;

using Refit;

public static class AzDevOpsApiHelpers
{
  /// <summary>
  /// The one set of options the client reads responses with.
  /// </summary>
  /// <remarks>
  /// Exposed, and shared with the deep probe, on purpose. The probe decides
  /// whether a response still fits our models by attempting to deserialize it;
  /// doing that with different options than the real calls use would make every
  /// answer meaningless — a body could parse under the probe's settings and fail
  /// under the client's, or the reverse.
  /// </remarks>
  public static JsonSerializerOptions SerializerOptions { get; } =
    new(JsonSerializerDefaults.Web)
    {
      PropertyNameCaseInsensitive = true,
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      Converters =
      {
        new ObjectToInferredTypesConverter(),
        new JsonStringEnumConverter(),
        new WorkItemRelationTypeConverter(),
        new WorkItemTypeConverter(),
      },
    };

  public static IHttpContentSerializer Serializer { get; } =
    new SystemTextJsonContentSerializer(SerializerOptions);
}
