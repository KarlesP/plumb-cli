namespace Plumb.Cli.Commands;

using System.CommandLine;

using Plumb.AzureDevOps.Api;
using Plumb.AzureDevOps.Api.Models;

using Microsoft.Extensions.DependencyInjection;

internal static class VariableGroupCommands
{
    public static Command Build()
    {
        var vg = new Command("vg", "Handles whole variable groups.");
        vg.Aliases.Add("variableGroup");
        vg.Add(BuildClone());
        return vg;
    }

    private static Command BuildClone()
    {
        var group = new Argument<string>("group")
        {
            Description = "Name pattern of the variable group(s) to copy.",
        };

        // the prior toolset took five positionals and declared them with indexes 0,1,2,3,5
        // — index 4 was skipped, which is a latent binding bug. Named pairs remove
        // the ordering hazard entirely.
        var from = new Option<string>("--from")
        {
            Description = "Source, as <organization>/<project>.",
            Required = true,
        };
        var to = new Option<string>("--to")
        {
            Description = "Destination, as <organization>/<project>.",
            Required = true,
        };
        var exact = new Option<bool>("--exact")
        {
            Description = "Match the group name exactly instead of as a substring.",
        };

        var command = new Command("clone", "Clones variable groups into another organization or project.");
        command.Add(group);
        command.Add(from);
        command.Add(to);
        command.Add(exact);

        command.SetAction(async (parse, cancellationToken) =>
        {
            var settings = GlobalOptions.Bind(parse, Console.IsOutputRedirected);

            if (!TrySplit(parse.GetRequiredValue(from), out var fromOrg, out var fromProject)
                || !TrySplit(parse.GetRequiredValue(to), out var toOrg, out var toProject))
            {
                await Console.Error.WriteLineAsync("plumb: --from and --to must be <organization>/<project>");
                return 1;
            }

            await using var provider = AppServices.Build(settings);
            var api = provider.GetRequiredService<AzureDevOpsApiWrapper>();

            var target = (await api.GetProjects(toOrg).ToListAsync(cancellationToken))
                .SingleOrDefault(p => p.Name.Equals(toProject, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                await Console.Error.WriteLineAsync($"plumb: destination project '{toProject}' does not exist in '{toOrg}'");
                return 404;
            }

            var pattern = parse.GetRequiredValue(group);
            var wantExact = parse.GetValue(exact);

            var groups = (await api.GetVariableGroups(
                    Uri.EscapeDataString(fromOrg),
                    Uri.EscapeDataString(fromProject))
                .ToListAsync(cancellationToken))
                .Where(g => wantExact
                    ? g.Name.Equals(pattern, StringComparison.OrdinalIgnoreCase)
                    : g.Name.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (groups.Count == 0)
            {
                Console.WriteLine($"No variable group in {fromOrg}/{fromProject} matches '{pattern}'.");
                return 0;
            }

            var projectReference = new Dictionary<string, string>
            {
                ["id"] = target.Id.ToString(),
                ["name"] = Uri.EscapeDataString(target.Name),
            };

            var cloned = 0;
            foreach (var source in groups)
            {
                var copy = new VariableGroupCreate(
                    source.Description,
                    source.Name,
                    source.Type,
                    [new VariableGroupProjectReference(source.Description, source.Name, projectReference)],
                    source.Variables);

                // Secret values are never returned by the API, so they cannot be
                // copied. Blank them and tell the operator exactly what has to be
                // re-entered by hand at the destination.
                var secrets = copy.Variables.Where(v => v.Value.IsSecret).ToList();
                foreach (var secret in secrets)
                {
                    secret.Value.Value = string.Empty;
                }

                var response = await api.CreateVariableGroup(Uri.EscapeDataString(toOrg), copy);
                if (!response.IsSuccessStatusCode)
                {
                    await Console.Error.WriteLineAsync(
                        $"plumb: failed to clone '{source.Name}': {(int)response.StatusCode} {response.StatusCode}");
                    continue;
                }

                cloned++;
                Console.WriteLine($"Cloned {source.Name} into {toOrg}/{toProject}");
                foreach (var secret in secrets)
                {
                    Console.WriteLine($"  secret to set by hand: {secret.Key}");
                }
            }

            Console.WriteLine($"Cloned {cloned} of {groups.Count} variable group(s).");
            return cloned == groups.Count ? 0 : 1;
        });

        return command;
    }

    internal static bool TrySplit(string value, out string organization, out string project)
    {
        organization = string.Empty;
        project = string.Empty;

        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        organization = parts[0];
        project = parts[1];
        return true;
    }
}
