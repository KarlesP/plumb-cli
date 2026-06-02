namespace Plumb.Cli.Commands;

using System.CommandLine;

using Plumb.AzureDevOps.Api;
using Plumb.CliServices.Scaffolding;

/// <summary>
/// <c>plumb repo init</c> — writes the branching, versioning and pipeline
/// configuration for a repository.
/// </summary>
/// <remarks>
/// Host-agnostic: the provider decides which CI dialect and protection format
/// gets written, and nothing here talks to a server. That is why this command
/// needs neither <c>--devops</c> nor credentials, unlike every other command in
/// the tool.
/// </remarks>
internal static class RepoCommands
{
    public static Command Build()
    {
        var repo = new Command("repo", "Sets up repositories: branching, versioning and pipelines.");
        repo.Add(BuildInit());
        return repo;
    }

    private static Command BuildInit()
    {
        var strategy = new Option<string>("--strategy")
        {
            Description = "Branching model: trunk, gitflow or monorepo.",
            Required = true,
        };
        strategy.AcceptOnlyFromAmong("trunk", "gitflow", "monorepo");

        var provider = new Option<string>("--provider")
        {
            Description = $"Host to write the pipeline for: {string.Join(", ", RepoProviders.Names)}.",
            Required = true,
        };
        provider.AcceptOnlyFromAmong([.. RepoProviders.Names]);

        var components = new Option<string[]>("--components")
        {
            Description = "Monorepo components, as path[:tag-prefix], comma separated.",
            AllowMultipleArgumentsPerToken = true,
        };

        var gitVersion = new Option<FileInfo?>("--gitversion")
        {
            Description = "Use this GitVersion.yml verbatim instead of generating one.",
        };

        var into = new Option<DirectoryInfo?>("--into")
        {
            Description = "Directory to write into. Defaults to the current directory.",
        };

        var dryRun = new Option<bool>("--dry-run")
        {
            Description = "Print what would be written and write nothing.",
        };

        var command = new Command(
            "init",
            "Writes GitVersion, pipeline and branch-protection configuration into a repository.");
        command.Add(strategy);
        command.Add(provider);
        command.Add(components);
        command.Add(gitVersion);
        command.Add(into);
        command.Add(dryRun);

        command.SetAction(parse =>
        {
            var settings = GlobalOptions.Bind(parse, Console.IsOutputRedirected, requiresServer: false);

            var request = new ScaffoldRequest(
                ParseStrategy(parse.GetRequiredValue(strategy)),
                parse.GetRequiredValue(provider),
                ParseComponents(parse.GetValue(components)),
                parse.GetValue(gitVersion) is { } file ? File.ReadAllText(file.FullName) : null);

            if (request.Strategy == BranchStrategy.Monorepo && request.Components?.Count is null or 0)
            {
                Console.Error.WriteLine(
                    "plumb: --strategy monorepo needs --components <path>[:<tag-prefix>]. "
                    + "Without components there is nothing to version separately, "
                    + "which is what monorepo mode is for.");
                return 1;
            }

            var root = (parse.GetValue(into) ?? new DirectoryInfo(Directory.GetCurrentDirectory())).FullName;
            var isDryRun = parse.GetValue(dryRun);

            var plan = Scaffolder.Plan(request);
            var results = ScaffoldWriter.Apply(root, plan, isDryRun, overwrite: settings.Yes);

            // Checked after the plan is applied rather than before, so the report
            // names every file that would be clobbered instead of only the first.
            if (!isDryRun && ScaffoldWriter.WouldClobber(results))
            {
                Report(results, isDryRun, root);
                Console.Error.WriteLine();
                Console.Error.WriteLine(
                    "plumb: refusing to overwrite existing files. Re-run with --yes to replace them, "
                    + "or --dry-run to see the difference first. Nothing was written.");
                return 1;
            }

            Report(results, isDryRun, root);
            return 0;
        });

        return command;
    }

    private static void Report(IReadOnlyList<WriteResult> results, bool dryRun, string root)
    {
        Console.WriteLine(dryRun ? $"Would write into {root}:" : $"Wrote into {root}:");
        Console.WriteLine();

        var width = results.Max(r => r.File.Path.Length);
        foreach (var result in results)
        {
            var label = result.Outcome switch
            {
                WriteOutcome.Created => dryRun ? "new" : "created",
                WriteOutcome.Overwritten => "overwritten",
                WriteOutcome.Unchanged => "unchanged",
                _ => "EXISTS, would be overwritten",
            };

            Console.WriteLine($"  {result.File.Path.PadRight(width)}  {label}");
        }

        if (!dryRun)
        {
            return;
        }

        // On a dry run the content is the point: a file list alone does not let
        // anyone judge whether the thing about to be written is correct.
        foreach (var result in results)
        {
            Console.WriteLine();
            Console.WriteLine($"----- {result.File.Path} " + new string('-', Math.Max(0, 60 - result.File.Path.Length)));
            Console.WriteLine(result.File.Content.TrimEnd());
        }
    }

    private static BranchStrategy ParseStrategy(string value) => value switch
    {
        "trunk" => BranchStrategy.Trunk,
        "gitflow" => BranchStrategy.GitFlow,
        "monorepo" => BranchStrategy.Monorepo,
        _ => throw new UnknownStrategyException(value),
    };

    /// <summary>
    /// Parses <c>path</c> or <c>path:tag-prefix</c>.
    /// </summary>
    /// <remarks>
    /// A missing prefix is derived from the last path segment rather than left
    /// empty. Two components sharing a prefix read each other's tags and end up
    /// sharing a version, which defeats the point of the mode.
    /// </remarks>
    internal static IReadOnlyList<ScaffoldComponent> ParseComponents(string[]? values)
    {
        if (values is null || values.Length == 0)
        {
            return [];
        }

        return
        [
            .. values
                .SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Select(entry =>
                {
                    var parts = entry.Split(':', 2, StringSplitOptions.TrimEntries);
                    var path = parts[0].Replace('\\', '/').TrimEnd('/');
                    var prefix = parts.Length > 1 && parts[1].Length > 0
                        ? parts[1]
                        : path.Split('/')[^1] + "-v";

                    return new ScaffoldComponent(path, prefix);
                }),
        ];
    }
}

/// <summary>The requested branching strategy does not exist.</summary>
internal sealed class UnknownStrategyException(string value)
    : PlumbException($"unknown strategy '{value}'. Known strategies: trunk, gitflow, monorepo.");
