namespace Plumb.CliServices.Services;

using Plumb.AzureDevOps.Api;
using Plumb.AzureDevOps.Api.Models;
using Plumb.CliServices.Parameters;

using Microsoft.Extensions.Logging;

using Refit;

public class VariableReplaceService
{
  private readonly ILogger<VariableReplaceService> logger;
  private readonly AzureDevOpsApiWrapper apiWrapper;

  public VariableReplaceService(AzureDevOpsApiWrapper apiWrapper, ILogger<VariableReplaceService> logger)
  {
    this.logger = logger;
    this.apiWrapper = apiWrapper;
  }

  public async Task<List<ApiResponse<VariableGroup>>> VariableReplaceAsyncService(VariableReplaceParameters replaceParams)
  {
    var filteredVariables = FilterByUserSelection(replaceParams);
    var updatedVariables = UpdateVariables(replaceParams, filteredVariables);
    var requestBodies = CreateVariableGroupUpdateRequestBody(updatedVariables);
    var responses = new List<ApiResponse<VariableGroup>>();

    foreach (var project in requestBodies.Keys)
    {
      foreach (var variableGroup in requestBodies[project].ToList())
      {
        var response = await apiWrapper.UpdateVariableGroup(
          replaceParams.Organization, project, variableGroup.Key, variableGroup.Value);
        if (response.IsSuccessStatusCode)
        {
          logger.VariableIsUpdatedWithValue(project, variableGroup.Value.Name, replaceParams.Query ?? string.Empty, replaceParams.NewValue);
        }
        else
        {
          logger.VariableHasNotBeenUpdated(project, variableGroup.Value.Name, replaceParams.Query ?? string.Empty, replaceParams.NewValue);
        }

        responses.Add(response);
      }
    }

    /*Dictionary<int, VariableGroupUpdate> requestBodies = CreateVariableGroupUpdateRequestBody6(updatedVariables);

    foreach (var id in requestBodies.Keys)
    {
      var response = await api.UpdateVariableGroup6(id, requestBodies[id]);
      responses.Add(response);
    }*/

    return responses;
  }

  private static Dictionary<Project, List<VariableGroup>> FilterByUserSelection(VariableReplaceParameters replaceParams)
  {
    var inputVariables = replaceParams.Variables ?? new Dictionary<Project, List<VariableGroup>>();

    var userSelection = replaceParams.UserSelection ?? new Dictionary<string, List<string>>();

    var filteredVariables = new Dictionary<Project, List<VariableGroup>>();

    foreach (var project in inputVariables.Keys)
    {
      if (userSelection.ContainsKey(project.Name))
      {
        filteredVariables.TryAdd(project, new List<VariableGroup>());

        foreach (var choice in userSelection[project.Name])
        {
          var keys = inputVariables[project]
            .Where(x => x.Name.Equals(choice))
            .ToList();

          foreach (var key in keys)
          {
            filteredVariables[project].Add(key);
          }
        }
      }
    }

    return filteredVariables;
  }

  private static Dictionary<Project, List<VariableGroup>> UpdateVariables(VariableReplaceParameters replaceParams, Dictionary<Project, List<VariableGroup>> inputVariables)
  {
    Func<bool?, KeyValuePair<string, VariableValues>, string> fieldSelector = (searchInValues, kvp) => searchInValues ?? false ? kvp.Value.Value : kvp.Key;

    Func<bool?, string, string, bool> matchSelector = (exactMatch, src, query) => (exactMatch ?? false
      ? src?.Equals(query, StringComparison.InvariantCultureIgnoreCase)
      : src?.Contains(query, StringComparison.InvariantCultureIgnoreCase)) ?? false;

    foreach (var project in inputVariables.Keys)
    {
      for (var i = 0; i < inputVariables[project].Count; i++)
      {
        var keysToUpdate = inputVariables[project][i].Variables
          .Where(x => matchSelector(replaceParams.ExactMatch, fieldSelector(replaceParams.SearchInValues, x), replaceParams.Query ?? string.Empty))
          .ToDictionary(x => x.Key, x => x.Value);

        foreach (var key in keysToUpdate)
        {
          keysToUpdate[key.Key].Value = replaceParams.NewValue;
        }
      }
    }

    return inputVariables;
  }

  private static Dictionary<string, Dictionary<int, VariableGroupUpdate>> CreateVariableGroupUpdateRequestBody(Dictionary<Project, List<VariableGroup>> inputVariables)
  {
    var requestBodies = new Dictionary<string, Dictionary<int, VariableGroupUpdate>>();

    foreach (var projectTmp in inputVariables.Keys)
    {
      var variablesToUpdate = new Dictionary<int, VariableGroupUpdate>();
      foreach (var variableGroup in inputVariables[projectTmp])
      {
        var groupId = variableGroup.Id;
        var variableGroupUpdate = new VariableGroupUpdate(
          variableGroup.Description,
          variableGroup.Name,
          variableGroup.Type,
          variableGroup.VariableGroupProjectReferences,
          variableGroup.Variables);
        variablesToUpdate.TryAdd(groupId, variableGroupUpdate);
      }

      var project = projectTmp.Name;
      requestBodies.TryAdd(project, variablesToUpdate);
    }

    return requestBodies;
  }

  /*private Dictionary<int, VariableGroupUpdate> CreateVariableGroupUpdateRequestBody6(Dictionary<Project, List<VariableGroup>> inputVariables)
  {
    var requestBodies = new Dictionary<int, VariableGroupUpdate>();

    foreach (var projectTmp in inputVariables.Keys)
    {
      var variablesToUpdate = new Dictionary<int, VariableGroupUpdate>();
      foreach (var variableGroup in inputVariables[projectTmp])
      {
        var groupId = variableGroup.Id;
        var variableGroupUpdate = new VariableGroupUpdate(
          variableGroup.Description,
          variableGroup.Name,
          variableGroup.ProviderData,
          variableGroup.Type,
          variableGroup.VariableGroupProjectReferences,
          variableGroup.Variables);
        requestBodies.TryAdd(groupId, variableGroupUpdate);
      }
    }

    return requestBodies;
  }*/
}
