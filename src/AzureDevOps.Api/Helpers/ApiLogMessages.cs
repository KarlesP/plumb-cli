namespace Plumb.AzureDevOps.Api.Helpers;

using System.Net;

using Microsoft.Extensions.Logging;

internal static partial class ApiLogMessages
{
  [LoggerMessage(
    EventId = 100,
    Level = LogLevel.Information,
    Message = "Requesting {Method} - {Uri}")]
  public static partial void BeginRequest(this ILogger logger, HttpMethod method, Uri uri);

  [LoggerMessage(
    EventId = 200,
    Level = LogLevel.Information,
    Message = "Request complete after {ellapsed}ms - {StatusCode}")]
  public static partial void CompleteRequest(this ILogger logger, double ellapsed, HttpStatusCode statusCode);
}
