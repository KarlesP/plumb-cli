namespace Plumb.CliServices.Parameters;

using Plumb.AzureDevOps.Api.Models;

public class VariableReplaceParameters : VariableSearchParameters
{
  public string NewValue { get; init; } = string.Empty;

  public string? Project { get; init; } = string.Empty;

  public string? VariableGroup { get; init; }

  public bool? Unattended { get; init; }

  public Dictionary<string, List<string>>? UserSelection { get; set; }

  public Dictionary<Project, List<VariableGroup>>? Variables { get; set; }
}

public static class VariableGroupField
{
  public static readonly string Application = "Application";
  public static readonly string Environment = "Environment";
  public static readonly string Server = "Server";
}
