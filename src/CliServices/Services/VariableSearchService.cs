namespace Plumb.CliServices.Services;

using System;
using System.Text.RegularExpressions;

using Plumb.AzureDevOps.Api;
using Plumb.AzureDevOps.Api.Models;
using Plumb.CliServices.Parameters;

using Microsoft.Extensions.Logging;

using Refit;

public class VariableSearchService
{
  private static readonly Regex RegexQuery =
    new Regex(
      @"(?(?=((?<Application>.*?)_(?<Environment>.*?)_(?<Server>.*))|((?<Application>.*?)_(?<Environment>.*))|(?<Application>.*)))",
      RegexOptions.Compiled | RegexOptions.CultureInvariant);

  private static readonly Regex RegexVGroup = new Regex(@"(?<Application>.*?)_(?<Environment>.*?)_(?<Server>.*)",
    RegexOptions.Compiled | RegexOptions.CultureInvariant);

  private readonly ILogger<VariableSearchService> logger;
  private readonly AzureDevOpsApiWrapper apiWrapper;

  public VariableSearchService(AzureDevOpsApiWrapper apiWrapper, ILogger<VariableSearchService> logger)
  {
    this.logger = logger;
    this.apiWrapper = apiWrapper;
  }

  public async Task<Dictionary<Project, List<VariableGroup>>> VariableSearchAsyncService(
    VariableSearchParameters searchParams)
  {
    var variables = new Dictionary<Project, List<VariableGroup>>();
    var projects = await apiWrapper.GetProjects(searchParams.Organization).ToListAsync();

    foreach (var p in projects)
    {
      var response = await apiWrapper.GetVariableGroups(searchParams.Organization, p.Name).ToListAsync();

      if (response.Count == 0)
      {
        continue;
      }

      variables.TryAdd(p, response);

      for (var i = 0; i < variables[p].Count; i++)
      {
        var keys = variables[p][i]
          .Variables
          .Where(x => MatchSelector(searchParams.ExactMatch, FieldSelector(searchParams.SearchInValues, x),
            searchParams.Query ?? string.Empty))
          .ToDictionary(x => x.Key, x => x.Value);

        if (!keys.Any())
        {
          variables[p].RemoveAt(i);
          i--;
        }
      }

      if (!variables[p].Any())
      {
        variables.Remove(p);
      }
    }

    return variables;
  }

  public async Task<Dictionary<Project, List<VariableGroup>>> VariableSearchAsyncService(
    VariableReplaceParameters replaceParams)
  {
    Func<string?, string, bool> matchProjectSelector =
      (query, src) => query?.Equals(src, StringComparison.InvariantCultureIgnoreCase) ?? false;

    Func<Match, string, string> getVGroupField = (query, field) => query.Groups[field].Value;

    Func<Match, Match, string, bool> matchVGroupSelector = (query, src, field) =>
      string.IsNullOrEmpty(getVGroupField(query, field)) || query.Groups[field]
        .Value.Equals(src.Groups[field].Value, StringComparison.InvariantCultureIgnoreCase);

    var searchParams = new VariableSearchParameters
    {
      Organization = replaceParams.Organization,
      SearchInValues = replaceParams.SearchInValues,
      Query = replaceParams.Query,
      ExactMatch = replaceParams.ExactMatch,
    };
    var variables = await VariableSearchAsyncService(searchParams);
    var matchVGroupQuery = !string.IsNullOrEmpty(replaceParams.VariableGroup)
      ? RegexQuery.Match(replaceParams.VariableGroup)
      : null;

    foreach (var p in variables.Keys)
    {
      if (replaceParams.Project != null
          && !matchProjectSelector(replaceParams.Project, p.Name))
      {
        variables.Remove(p);
        continue;
      }

      if (matchVGroupQuery != null)
      {
        var keys = variables[p]
          .Where(x =>
          {
            var matchVGroup = RegexVGroup.Match(x.Name);
            return matchVGroupSelector(matchVGroupQuery, matchVGroup, VariableGroupField.Application)
                   && matchVGroupSelector(matchVGroupQuery, matchVGroup, VariableGroupField.Environment)
                   && matchVGroupSelector(matchVGroupQuery, matchVGroup, VariableGroupField.Server);
          })
          .Select(x => x)
          .ToArray();

        foreach (var vgroup in variables[p].ToList())
        {
          if (!keys.Contains(vgroup))
          {
            variables[p].Remove(vgroup);
          }
        }
      }

      if (!variables[p].Any())
      {
        variables.Remove(p);
      }
    }

    return variables;
  }

  public string FieldSelector(bool? searchInValues, KeyValuePair<string, VariableValues> kvp)
  {
    return searchInValues ?? false
      ? kvp.Value.Value
      : kvp.Key;
  }

  public bool MatchSelector(bool? exactMatch, string src, string query)
  {
    return (exactMatch ?? false
      ? src?.Equals(query, StringComparison.InvariantCultureIgnoreCase)
      : src?.Contains(query, StringComparison.InvariantCultureIgnoreCase)) ?? false;
  }
}
