namespace Plumb.CliServices.Scaffolding;

using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>Azure Pipelines YAML and a branch-policy description.</summary>
public sealed class AzureDevOpsProvider : IRepoProvider
{
    public string Name => "azdo";

    public IEnumerable<GeneratedFile> Emit(ScaffoldRequest request)
    {
        yield return new GeneratedFile("azure-pipelines.yml", Pipeline(request));
        yield return new GeneratedFile("branch-policies.json", Policies(request));
    }

    private static string Pipeline(ScaffoldRequest request)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Azure Pipelines.");
        builder.AppendLine("#");
        builder.AppendLine("# The GitVersion major version is pinned. The v5-to-v6 rename inverted the");
        builder.AppendLine("# meaning of ContinuousDelivery, so an unpinned task can produce different");
        builder.AppendLine("# versions from identical history with no change on your side.");
        builder.AppendLine();
        builder.AppendLine("trigger:");
        builder.AppendLine("  branches:");
        builder.AppendLine("    include:");

        foreach (var branch in RepoProviders.ProtectedBranches(request.Strategy))
        {
            builder.AppendLine($"      - {branch}");
        }

        var paths = RepoProviders.ComponentPaths(request);
        if (paths.Count > 0)
        {
            builder.AppendLine("  paths:");
            builder.AppendLine("    include:");
            foreach (var path in paths)
            {
                builder.AppendLine($"      - {path}");
            }

            builder.AppendLine("  # Without this filter every component rebuilds on every commit.");
        }

        builder.AppendLine();
        builder.AppendLine("pool:");
        builder.AppendLine("  vmImage: ubuntu-latest");
        builder.AppendLine();
        builder.AppendLine("steps:");
        builder.AppendLine("  - checkout: self");
        builder.AppendLine("    fetchDepth: 0   # GitVersion reads history; a shallow clone fails outright");
        builder.AppendLine();
        builder.AppendLine("  - task: gitversion/setup@0");
        builder.AppendLine("    inputs:");
        builder.AppendLine($"      versionSpec: '{GitVersionGenerator.GitVersionMajor}.x'");
        builder.AppendLine();
        builder.AppendLine("  - task: gitversion/execute@0");
        builder.AppendLine("    name: version");
        builder.AppendLine();
        builder.AppendLine("  - script: echo \"building $(version.semVer)\"");
        builder.AppendLine("    displayName: Show the computed version");

        return builder.ToString();
    }

    /// <summary>
    /// Azure DevOps has no file format for branch policies — they are REST calls
    /// or portal settings. This is emitted as a description of the intent, with
    /// the commands to apply it, rather than pretending a config file exists.
    /// </summary>
    private static string Policies(ScaffoldRequest request)
    {
        var branches = RepoProviders.ProtectedBranches(request.Strategy);
        var lines = branches.Select(b => $$"""
              {
                "branch": "refs/heads/{{b}}",
                "minimumApproverCount": 1,
                "resetOnSourcePush": true,
                "blockDirectPush": true
              }
            """.TrimEnd());

        return $$"""
            {
              "$comment": [
                "Azure DevOps branch policies are REST calls, not a file. This records the",
                "intent so it is reviewable, and the CLI below applies it.",
                "",
                "  az repos policy approver-count create \\",
                "    --branch <branch> --repository-id <id> --blocking true \\",
                "    --enabled true --minimum-approver-count 1 --reset-on-source-push true"
              ],
              "policies": [
            {{string.Join(",\n", lines)}}
              ]
            }

            """;
    }
}
