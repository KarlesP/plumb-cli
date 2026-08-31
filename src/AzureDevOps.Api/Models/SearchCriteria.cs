namespace Plumb.AzureDevOps.Api.Models;

using Plumb.AzureDevOps.Api.Enums;

using Refit;

public record CommitSearchCriteria
  (
    [property: AliasAs("$skip")] int? Skip = null,
    [property: AliasAs("$top")] int? Top = null,
    [property: AliasAs("compareVersion.version")]
    string? Version = null,
    [property: AliasAs("compareVersion.versionType")]
    GitVersionType? VersionType = null,
    [property: AliasAs("searchCriteria.includeLinks")]
    bool IncludeLinks = false,
    [property: AliasAs("searchCriteria.includeWorkItems")]
    bool IncludeWorkItems = true,
    [property: AliasAs("searchCriteria.showOldestCommitsFirst")]
    bool ShowOldestCommitsFirst = true)
  : SearchCriteria;

public record SearchCriteria();
