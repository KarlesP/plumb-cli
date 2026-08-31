namespace Plumb.CliServices.Scaffolding;

using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>GitHub Actions workflow and a repository ruleset.</summary>
public sealed class GitHubProvider : IRepoProvider
{
    public string Name => "github";

    public IEnumerable<GeneratedFile> Emit(ScaffoldRequest request)
    {
        yield return new GeneratedFile(".github/workflows/build.yml", Workflow(request));
        yield return new GeneratedFile(".github/rulesets/protected-branches.json", Ruleset(request));
    }

    private static string Workflow(ScaffoldRequest request)
    {
        var branches = RepoProviders.ProtectedBranches(request.Strategy);
        var builder = new StringBuilder();

        builder.AppendLine("name: build");
        builder.AppendLine("#");
        builder.AppendLine("# The GitVersion major version is pinned. The v5-to-v6 rename inverted the");
        builder.AppendLine("# meaning of ContinuousDelivery, so an unpinned install can produce different");
        builder.AppendLine("# versions from identical history with no change on your side.");
        builder.AppendLine();
        builder.AppendLine("on:");
        builder.AppendLine("  push:");
        builder.AppendLine($"    branches: [{string.Join(", ", branches)}]");

        var paths = RepoProviders.ComponentPaths(request);
        if (paths.Count > 0)
        {
            builder.AppendLine("    paths:");
            foreach (var path in paths)
            {
                builder.AppendLine($"      - '{path}/**'");
            }

            builder.AppendLine("    # Without this filter every component rebuilds on every commit.");
        }

        builder.AppendLine("  pull_request:");
        builder.AppendLine($"    branches: [{string.Join(", ", branches)}]");
        builder.AppendLine();
        builder.AppendLine("permissions:");
        builder.AppendLine("  contents: read");
        builder.AppendLine();
        builder.AppendLine("jobs:");
        builder.AppendLine("  build:");
        builder.AppendLine("    runs-on: ubuntu-latest");
        builder.AppendLine("    steps:");
        builder.AppendLine("      - uses: actions/checkout@v4");
        builder.AppendLine("        with:");
        builder.AppendLine("          fetch-depth: 0   # GitVersion reads history; a shallow clone fails");
        builder.AppendLine();
        builder.AppendLine("      - uses: gittools/actions/gitversion/setup@v1");
        builder.AppendLine("        with:");
        builder.AppendLine($"          versionSpec: '{GitVersionGenerator.GitVersionMajor}.x'");
        builder.AppendLine();
        builder.AppendLine("      - id: version");
        builder.AppendLine("        uses: gittools/actions/gitversion/execute@v1");
        builder.AppendLine();
        builder.AppendLine("      - run: echo \"building ${{ steps.version.outputs.semVer }}\"");

        return builder.ToString();
    }

    private static string Ruleset(ScaffoldRequest request)
    {
        var refs = RepoProviders.ProtectedBranches(request.Strategy)
            .Select(b => $"          \"refs/heads/{b}\"");

        return $$"""
            {
              "name": "protected-branches",
              "target": "branch",
              "enforcement": "active",
              "conditions": {
                "ref_name": {
                  "include": [
            {{string.Join(",\n", refs)}}
                  ],
                  "exclude": []
                }
              },
              "rules": [
                { "type": "deletion" },
                { "type": "non_fast_forward" },
                {
                  "type": "pull_request",
                  "parameters": {
                    "required_approving_review_count": 1,
                    "dismiss_stale_reviews_on_push": true,
                    "required_review_thread_resolution": true
                  }
                }
              ]
            }

            """;
    }
}
