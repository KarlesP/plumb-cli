namespace Plumb.AzureDevOps.Api.Models;

using Plumb.AzureDevOps.Api.Enums;

public record Result<T>(List<T> Value, int Count);

public record Repository(
  Guid Id,
  string Name,
  Uri Url,
  Project Project,
  string DefaultBranch,
  Uri WebUrl,
  Uri SshUrl,
  Uri RemoteUrl,
  int Size);

public record Project(
  Guid Id,
  string Name,
  string Description,
  Uri Url,
  string Visibility,
  DateTimeOffset LastUpdate,
  int Revision,
  ProjectState State);
