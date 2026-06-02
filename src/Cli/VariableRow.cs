namespace Plumb.Cli;

using Plumb.AzureDevOps.Api.Models;
using Plumb.CliServices.Parameters;
using Plumb.CliServices.Services;

/// <summary>
/// One matched variable, flattened out of the nested project / variable-group /
/// key structure the services return. Both the headless renderers and the TUI
/// consume this shape, so neither owns the flattening.
/// </summary>
internal sealed record VariableRow(string Project, string Group, string Key, string Value, bool IsSecret)
{
    public const string SecretPlaceholder = "***secret***";

    /// <summary>Value as it should be shown: secrets are never rendered.</summary>
    public string DisplayValue => IsSecret ? SecretPlaceholder : Value;
}

internal static class VariableRows
{
    /// <summary>
    /// Flattens a search result and applies the per-key match test.
    /// <para>
    /// The service filters whole variable groups, but a matching group still
    /// contains non-matching keys — the prior toolset re-tested each key while drawing
    /// its table, which is why the filter has to be reapplied here rather than
    /// trusted from the service.
    /// </para>
    /// </summary>
    public static List<VariableRow> Flatten(
        IReadOnlyDictionary<Project, List<VariableGroup>> variables,
        VariableSearchService searchService,
        VariableSearchParameters searchParams)
    {
        var rows = new List<VariableRow>();

        foreach (var (project, groups) in variables)
        {
            foreach (var group in groups)
            {
                foreach (var kvp in group.Variables)
                {
                    var field = searchService.FieldSelector(searchParams.SearchInValues, kvp);
                    if (!searchService.MatchSelector(searchParams.ExactMatch, field, searchParams.Query ?? string.Empty))
                    {
                        continue;
                    }

                    rows.Add(new VariableRow(
                        project.Name,
                        group.Name,
                        kvp.Key,
                        kvp.Value.Value,
                        kvp.Value.IsSecret));
                }
            }
        }

        return rows;
    }
}
