namespace Plumb.AzureDevOps.Api;

using Plumb.AzureDevOps.Api.Enums;
using Plumb.AzureDevOps.Api.Models;

using Refit;

public interface IAzureDevOpsApi
{
  [Get("/{organization}/{project}/_apis/distributedtask/variablegroups")]
  public Task<ApiResponse<Result<VariableGroup>>> GetVariableGroups(
    string project,
    string organization = "DefaultCollection",
    [AliasAs("$top")] int top = 100,
    string? continuationToken = "");

  [Get("/{organization}/{project}/_apis/distributedtask/variablegroups/{groupId}")]
  public Task<ApiResponse<VariableGroup>> GetVariableGroup(string organization, string project, string groupId);

  [Post("/{organization}/_apis/distributedtask/variablegroups")]
  public Task<ApiResponse<VariableGroup>> CreateVariableGroup(string organization, VariableGroupCreate body);

  [Get("/{project}/_apis/git/repositories")]
  public Task<Result<Repository>> GetAllRepositories(string project);

  [Get("/{project}/_apis/git/repositories/{repository}")]
  public Task<Repository> GetRepository(string project, string repository);

  [Get("/{project}/_apis/git/repositories/{repository}/refs")]
  public Task<Result<GitRef>> GetRefs(
    string project,
    string repository,
    bool peelTags = true,
    string? filter = null,
    string? filterContains = null);

  [Get("/{project}/_apis/git/repositories/{repository}/annotatedtags/{tagId}")]
  public Task<GitAnnotatedTag> GetTag(string project, string repository, string tagId);

  [Get("/_apis/wit/workItems/{id}")]
  public Task<WorkItem> GetWorkItem(long id);

  [Get("/{project}/_apis/wit/workitems")]
  public Task<Result<WorkItem>> GetWorkItems(
    string project,
    long[] ids,
    [AliasAs("$expand")] WorkItemExpand? expand = WorkItemExpand.All);

  [Get("/{organization}/_apis/projects")]
  public Task<ApiResponse<Result<Project>>> GetAllProjects(string organization);

  public Task<Result<GitRef>> GetRefs(
    Project project,
    Repository repository,
    bool peelTags = true,
    string? filter = null,
    string? filterContains = null)
    => GetRefs(project.Id.ToString("D"), repository.Id.ToString("D"), peelTags, filter, filterContains);

  public Task<Result<Repository>> GetAllRepositories(Project project)
    => GetAllRepositories(project.Id.ToString("D"));

  [Get("/{project}/_apis/git/repositories/{repository}/commits")]
  public Task<Result<GitCommitRef>> GetCommits(
    string project,
    string repository,
    CommitSearchCriteria criteria,
    [Query(Format = "o")] DateTime? fromDate = null,
    [Query(Format = "o")] DateTime? toDate = null);

  // The collection segment is not optional on-premises. the prior toolset declared this
  // one route without {organization} while every other route has it, so every
  // update went to /{project}/_apis/... and 404'd.
  [Put("/{organization}/{project}/_apis/distributedtask/variablegroups/{groupId}")]
  public Task<ApiResponse<VariableGroup>> UpdateVariableGroup(
    string organization,
    string project,
    int groupId,
    VariableGroupUpdate body);

  /*[Put("/_apis/distributedtask/variablegroups/{groupId}?api-version=6.0-preview.2")]
  public Task<ApiResponse<VariableGroup>> UpdateVariableGroup6(
    int groupId,
    VariableGroupUpdate body);*/

  public IAsyncEnumerable<GitCommitRef> GetCommits(
    Project project,
    Repository repository,
    CommitSearchCriteria criteria,
    DateTime? fromDate,
    DateTime? toDate)
  {
    Func<int, Task<Result<GitCommitRef>>> converter = (x) =>
      GetCommits(project.Name, repository.Name, criteria with { Skip = x }, fromDate, toDate);
    return converter.AsStreamingEnumerable();
  }

  private static async IAsyncEnumerable<T> Enumerate<T>(Func<string?, Task<ApiResponse<Result<T>>>> func)
  {
    string? token = null;
    bool hasNextPage;
    do
    {
      var response = await func(token);
      if (!response.IsSuccessStatusCode)
      {
        throw response.Error;
      }

      foreach (var result in response.Content.Value)
      {
        yield return result;
      }

      hasNextPage = response.Headers.TryGetValues("x-ms-continuationtoken", out var headers);
      token = headers?.FirstOrDefault();
    }
    while (hasNextPage);
  }
}
