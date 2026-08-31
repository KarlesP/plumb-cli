namespace Plumb.AzureDevOps.Api.Enums;

using Plumb.AzureDevOps.Api.Helpers;

public enum WorkItemType
{
  None,
  Task,
  Bug,
  UserStory,
}

internal class WorkItemTypeConverter : EnumToStringJsonConverter<WorkItemType>
{
  private static readonly Dictionary<WorkItemType, string> WorkItemRelations
    = new() { { WorkItemType.Task, "Task" }, { WorkItemType.UserStory, "User Story" }, { WorkItemType.Bug, "Bug" } };

  public WorkItemTypeConverter()
    : base(WorkItemRelations, WorkItemType.None)
  {
  }
}
