namespace Plumb.AzureDevOps.Api;

using System.Collections.Generic;
using System.Threading.Tasks;

using Plumb.AzureDevOps.Api.Models;

using Refit;

public class AzureDevOpsApiWrapper
{
  private readonly IAzureDevOpsApi api;

  public AzureDevOpsApiWrapper(IAzureDevOpsApi api)
  {
    this.api = api;
  }

  public virtual IAsyncEnumerable<Project> GetProjects(string organization = "DefaultCollection")
  {
    return AsyncEnumerableExtensions.Enumerate(x => api.GetAllProjects(organization));
  }

  public virtual IAsyncEnumerable<VariableGroup> GetVariableGroups(string organization, string project, int top = 100)
  {
    return AsyncEnumerableExtensions.Enumerate(x => api.GetVariableGroups(project, organization, top, x));
  }

  public Task<ApiResponse<VariableGroup>> GetVariableGroup(string organization, string project, string groupId)
  {
    return api.GetVariableGroup(organization, project, groupId);
  }

  public Task<ApiResponse<VariableGroup>> CreateVariableGroup(string organization, VariableGroupCreate body)
    => api.CreateVariableGroup(organization, body);

  public virtual Task<ApiResponse<VariableGroup>> UpdateVariableGroup(
    string organization, string project, int groupId, VariableGroupUpdate body)
  {
    return api.UpdateVariableGroup(organization, project, groupId, body);
  }
}
