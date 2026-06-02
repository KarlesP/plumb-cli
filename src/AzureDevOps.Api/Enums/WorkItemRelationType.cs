namespace Plumb.AzureDevOps.Api.Enums;

using Plumb.AzureDevOps.Api.Helpers;

public enum WorkItemRelationType
{
  None,
  Parent,
  Child,
  ArtifactLink,
  Related,
  AttachedFile,
}

internal class WorkItemRelationTypeConverter : EnumToStringJsonConverter<WorkItemRelationType>
{
  private static readonly Dictionary<WorkItemRelationType, string> WorkItemRelations
    = new()
    {
      { WorkItemRelationType.Parent, "System.LinkTypes.Hierarchy-Reverse" },
      { WorkItemRelationType.Child, "System.LinkTypes.Hierarchy-Forward" },
      { WorkItemRelationType.ArtifactLink, "ArtifactLink" },
      { WorkItemRelationType.Related, "System.LinkTypes.Related" },
      { WorkItemRelationType.AttachedFile, "AttachedFile" },
    };

  public WorkItemRelationTypeConverter()
    : base(WorkItemRelations, WorkItemRelationType.None)
  {
  }
}
