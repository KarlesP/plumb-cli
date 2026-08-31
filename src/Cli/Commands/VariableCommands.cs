namespace Plumb.Cli.Commands;

using System.CommandLine;

using Plumb.AzureDevOps.Api.Models;
using Plumb.CliServices.Parameters;
using Plumb.CliServices.Services;

using Plumb.Cli.Rendering;
using Plumb.Cli.Tui;

using Microsoft.Extensions.DependencyInjection;

internal static class VariableCommands
{
    public static Command Build()
    {
        var variable = new Command("variable", "Handles variables inside variable groups.");
        variable.Add(BuildSearch());
        variable.Add(BuildReplace());
        return variable;
    }

    private static Command BuildSearch()
    {
        var query = new Argument<string>("query") { Description = "Text to search for." };
        var values = new Option<bool>("--values") { Description = "Search variable values instead of names." };
        var exact = new Option<bool>("--exact") { Description = "Require an exact match instead of a substring match." };
        var project = new Option<string?>("--project", "-p") { Description = "Restrict the search to one project." };

        var command = new Command("search", "Searches for variable occurrences by name or value.");
        command.Add(query);
        command.Add(values);
        command.Add(exact);
        command.Add(project);

        command.SetAction(async (parse, cancellationToken) =>
        {
            var settings = GlobalOptions.Bind(parse, Console.IsOutputRedirected);
            await using var provider = AppServices.Build(settings);

            var searchService = provider.GetRequiredService<VariableSearchService>();
            var searchParams = new VariableSearchParameters
            {
                Organization = settings.Collection,
                Query = parse.GetRequiredValue(query),
                SearchInValues = parse.GetValue(values),
                ExactMatch = parse.GetValue(exact),
            };

            var variables = await searchService.VariableSearchAsyncService(searchParams);
            var rows = FilterByProject(
                VariableRows.Flatten(variables, searchService, searchParams),
                parse.GetValue(project));

            if (settings.Tui)
            {
                TuiApp.RunSearch(rows, searchParams.Query ?? string.Empty);
                return 0;
            }

            OutputWriter.Write(Console.Out, rows, settings.Format);
            return 0;
        });

        return command;
    }

    private static Command BuildReplace()
    {
        var query = new Argument<string>("query") { Description = "Text to search for." };
        var newValue = new Option<string>("--newvalue", "-n")
        {
            Description = "Value to write into every matching variable.",
            Required = true,
        };
        var group = new Option<string?>("--group", "-g")
        {
            Description = "Variable group name pattern: <Application>_<Environment>_<Server>.",
        };
        var project = new Option<string?>("--project", "-p") { Description = "Restrict the replacement to one project." };
        var values = new Option<bool>("--values") { Description = "Match against variable values instead of names." };

        var command = new Command("replace", "Searches by name or value and replaces after confirmation.");
        command.Add(query);
        command.Add(newValue);
        command.Add(group);
        command.Add(project);
        command.Add(values);

        command.SetAction(async (parse, cancellationToken) =>
        {
            var settings = GlobalOptions.Bind(parse, Console.IsOutputRedirected);

            // A mutation with no terminal to confirm at and no --yes is refused
            // rather than silently applied.
            if (!settings.Yes && Console.IsInputRedirected && !settings.Tui)
            {
                await Console.Error.WriteLineAsync(
                    "plumb: refusing to replace without a terminal to confirm at: pass --yes");
                return 1;
            }

            await using var provider = AppServices.Build(settings);
            var searchService = provider.GetRequiredService<VariableSearchService>();
            var replaceService = provider.GetRequiredService<VariableReplaceService>();

            var replaceParams = new VariableReplaceParameters
            {
                Organization = settings.Collection,
                Query = parse.GetRequiredValue(query),
                NewValue = parse.GetRequiredValue(newValue),
                VariableGroup = parse.GetValue(group),
                Project = parse.GetValue(project),
                SearchInValues = parse.GetValue(values),
                ExactMatch = true,
                Unattended = settings.Yes,
            };

            var variables = await searchService.VariableSearchAsyncService(replaceParams);
            var rows = VariableRows.Flatten(
                variables,
                searchService,
                new VariableSearchParameters
                {
                    Organization = settings.Collection,
                    Query = replaceParams.Query,
                    SearchInValues = replaceParams.SearchInValues,
                    ExactMatch = replaceParams.ExactMatch,
                });

            if (rows.Count == 0)
            {
                Console.WriteLine("No matching variables.");
                return 0;
            }

            // Only --tui opens Terminal.Gui. Without it the confirmation is
            // print-plan-then-confirm on stdout, so a headless run stays headless.
            var selection = settings.Tui
                ? TuiApp.ConfirmReplace(rows, replaceParams.NewValue)
                : settings.Yes || ConfirmHeadless(Console.In, Console.Out, rows, replaceParams.NewValue)
                    ? SelectEverything(variables)
                    : null;

            if (selection is null || selection.Count == 0)
            {
                Console.WriteLine("Nothing selected; no changes made.");
                return 0;
            }

            replaceParams.Variables = variables;
            replaceParams.UserSelection = selection;

            var responses = await replaceService.VariableReplaceAsyncService(replaceParams);
            var failed = responses.Count(r => !r.IsSuccessStatusCode);

            Console.WriteLine($"Updated {responses.Count - failed} of {responses.Count} variable groups.");
            return failed == 0 ? 0 : 1;
        });

        return command;
    }

    /// <summary>Project filtering, which the search service only applies on the replace path.</summary>
    private static List<VariableRow> FilterByProject(List<VariableRow> rows, string? project)
        => string.IsNullOrWhiteSpace(project)
            ? rows
            : rows.Where(r => r.Project.Equals(project, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// The headless confirmation: print the plan, then require an explicit "y".
    /// <para>
    /// All-or-nothing by design. Per-row selection is what the TUI is for; a
    /// headless run that needs a subset should narrow the query or use
    /// <c>--project</c> instead of picking from a list it cannot navigate.
    /// </para>
    /// </summary>
    internal static bool ConfirmHeadless(
        TextReader input, TextWriter output, IReadOnlyList<VariableRow> rows, string newValue)
    {
        output.WriteLine($"Plan: set {rows.Count} variable(s) to '{newValue}'.");
        output.WriteLine();
        OutputWriter.Write(output, rows, "table");
        output.WriteLine();
        output.Write($"Apply to all {rows.Count}? [y/N] ");

        // The caller already refuses a redirected stdin without --yes, so there
        // is a terminal here. A null read still counts as "no".
        return string.Equals(input.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, List<string>> SelectEverything(
        Dictionary<Project, List<VariableGroup>> variables)
        => variables.ToDictionary(
            kvp => kvp.Key.Name,
            kvp => kvp.Value.Select(g => g.Name).ToList());
}
