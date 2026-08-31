namespace Plumb.CliServices.Scaffolding;

using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>GitLab CI configuration and a protected-branch description.</summary>
public sealed class GitLabProvider : IRepoProvider
{
    public string Name => "gitlab";

    public IEnumerable<GeneratedFile> Emit(ScaffoldRequest request)
    {
        yield return new GeneratedFile(".gitlab-ci.yml", Pipeline(request));
        yield return new GeneratedFile("protected-branches.json", Protection(request));
    }

    private static string Pipeline(ScaffoldRequest request)
    {
        var branches = RepoProviders.ProtectedBranches(request.Strategy);
        var builder = new StringBuilder();

        builder.AppendLine("# GitLab CI.");
        builder.AppendLine("#");
        builder.AppendLine("# GIT_DEPTH is 0 on purpose. GitLab shallow-clones by default and GitVersion");
        builder.AppendLine("# cannot compute anything from a shallow clone — this is the single most");
        builder.AppendLine("# common way an otherwise correct configuration fails here.");
        builder.AppendLine("#");
        builder.AppendLine("# The GitVersion major version is pinned; the v5-to-v6 rename inverted the");
        builder.AppendLine("# meaning of ContinuousDelivery.");
        builder.AppendLine();
        builder.AppendLine("variables:");
        builder.AppendLine("  GIT_DEPTH: 0");
        builder.AppendLine();
        builder.AppendLine("stages:");
        builder.AppendLine("  - build");
        builder.AppendLine();
        builder.AppendLine("build:");
        builder.AppendLine("  stage: build");
        builder.AppendLine("  image: mcr.microsoft.com/dotnet/sdk:8.0");
        builder.AppendLine("  script:");
        builder.AppendLine(
            $"    - dotnet tool install --global GitVersion.Tool --version {GitVersionGenerator.GitVersionMajor}.*");
        builder.AppendLine("    - export PATH=\"$PATH:$HOME/.dotnet/tools\"");
        builder.AppendLine("    - dotnet-gitversion /showvariable SemVer");
        builder.AppendLine("  rules:");

        foreach (var branch in branches)
        {
            builder.AppendLine($"    - if: '$CI_COMMIT_BRANCH == \"{branch}\"'");
        }

        var paths = RepoProviders.ComponentPaths(request);
        if (paths.Count > 0)
        {
            builder.AppendLine("      changes:");
            foreach (var path in paths)
            {
                builder.AppendLine($"        - {path}/**/*");
            }

            builder.AppendLine("      # Without this filter every component rebuilds on every commit.");
        }

        return builder.ToString();
    }

    private static string Protection(ScaffoldRequest request)
    {
        var entries = RepoProviders.ProtectedBranches(request.Strategy).Select(b => $$"""
              {
                "name": "{{b}}",
                "push_access_level": 0,
                "merge_access_level": 40,
                "allow_force_push": false
              }
            """.TrimEnd());

        return $$"""
            {
              "$comment": [
                "GitLab protected branches are API calls, not a file. This records the intent",
                "so it is reviewable, and the CLI below applies it.",
                "",
                "  glab api projects/:id/protected_branches -X POST \\",
                "    -f name=<branch> -f push_access_level=0 -f merge_access_level=40",
                "",
                "push_access_level 0 means no one, so the branch can only change through a",
                "merge request."
              ],
              "protected_branches": [
            {{string.Join(",\n", entries)}}
              ]
            }

            """;
    }
}
