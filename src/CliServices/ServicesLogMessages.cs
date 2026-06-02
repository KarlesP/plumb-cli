namespace Plumb.CliServices;

using Microsoft.Extensions.Logging;

internal static partial class ServicesLogMessages
{
  [LoggerMessage(
  EventId = 200,
  Level = LogLevel.Information,
  Message = "Variable has been updated in {Project} - {VariableGroup}: {Key} {Value}")]
  public static partial void VariableIsUpdatedWithValue(
    this ILogger logger,
    string project,
    string variableGroup,
    string key,
    string value);

  [LoggerMessage(
    EventId = 201,
    Level = LogLevel.Error,
    Message = "Variable has not been updated in {Project} - {VariableGroup}: {Key} {Value}")]
  public static partial void VariableHasNotBeenUpdated(
    this ILogger logger,
    string project,
    string variableGroup,
    string key,
    string value);
}
