namespace Plumb.AzureDevOps.Api.Models;

public record VariableGroup(
  string Description,
  int Id,
  string Name,
  string Type,
  List<VariableGroupProjectReference> VariableGroupProjectReferences,
  Dictionary<string, VariableValues> Variables);

public record VariableGroupCreate(
  string Description,
  string Name,
  string Type,
  List<VariableGroupProjectReference> VariableGroupProjectReferences,
  Dictionary<string, VariableValues> Variables);

public record VariableValues
{
  public bool IsReadOnly { get; init; }

  public bool IsSecret { get; init; }

  public string Value { get; set; } = string.Empty;
}

public record VariableGroupUpdate(
  string Description,
  string Name,
  string Type,
  List<VariableGroupProjectReference> VariableGroupProjectReferences,
  Dictionary<string, VariableValues> Variables);

public record VariableGroupProjectReference(
  string Description,
  string Name,
  Dictionary<string, string> ProjectReference);
