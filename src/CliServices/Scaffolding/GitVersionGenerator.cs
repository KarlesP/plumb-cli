namespace Plumb.CliServices.Scaffolding;

using System;
using System.Text;

/// <summary>
/// Generates <c>GitVersion.yml</c> for a branching strategy.
/// </summary>
/// <remarks>
/// Outside the providers, and shared by all of them, because the versioning
/// configuration depends on the branching model and not on who hosts the
/// repository. Generating it inside each provider would mean maintaining the
/// same thing three times and letting the copies drift.
/// <para>
/// GitVersion 5 syntax: <c>tag:</c> not <c>label:</c>, <c>mode:</c> not
/// <c>deployment-mode:</c>, <c>is-mainline</c> not <c>is-main-branch</c>. The
/// v6 rename also inverted what <c>ContinuousDelivery</c> means, so a file that
/// parses under both produces different versions under each — which is why the
/// emitted pipelines pin the GitVersion major version.
/// </para>
/// </remarks>
public static class GitVersionGenerator
{
    public const string GitVersionMajor = "5";

    public static string Generate(ScaffoldRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.CustomGitVersion))
        {
            return request.CustomGitVersion;
        }

        return request.Strategy switch
        {
            BranchStrategy.Trunk => Trunk(),
            BranchStrategy.GitFlow => GitFlow(),
            BranchStrategy.Monorepo => Monorepo(request),
            _ => throw new ArgumentOutOfRangeException(nameof(request)),
        };
    }

    private static string Header() => """
        # GitVersion 5 syntax: `tag:` not `label:`, `mode:` not `deployment-mode:`.
        # The v6 rename also inverted the meaning of ContinuousDelivery, so pin the
        # GitVersion major version wherever this runs.
        """;

    private static string Trunk() => $"""
        {Header()}
        #
        # Trunk-based: one long-lived branch, short-lived branches off it. Releases
        # are tags on main, so main carries clean versions.
        mode: ContinuousDelivery
        tag-prefix: '[vV]?'

        branches:
          main:
            regex: ^main$|^master$
            mode: ContinuousDelivery
            tag: ''
            increment: Patch
            is-mainline: true

          feature:
            regex: ^features?[/-](?<BranchName>.+)
            mode: ContinuousDelivery
            tag: useBranchName
            increment: Inherit
            source-branches: [main]

        """;

    private static string GitFlow() => $"""
        {Header()}
        #
        # Promote-forward GitFlow: feature/* into main, main into develop, develop
        # into release/prod.
        #
        # The names do not carry their conventional roles: main is the integration
        # branch and release/prod is production. Every branch is configured
        # explicitly for that reason — a preset would put clean release numbers on
        # the integration branch and prerelease numbers on production, and nothing
        # would fail. The versions would simply be wrong.
        mode: ContinuousDelivery
        tag-prefix: '[vV]?'

        branches:
          # Production. Under the `release` key because that key's built-in regex
          # ^releases?[/-] also matches release/prod, and two configurations
          # matching one branch is a coin toss.
          release:
            regex: ^release/prod$
            mode: ContinuousDelivery
            tag: ''
            increment: Patch
            source-branches: [develop, hotfix]
            is-mainline: true
            is-release-branch: false

          # Staging. increment None: the version arrives from main already bumped
          # and this branch only adds an rc counter.
          develop:
            regex: ^dev(elop)?$
            mode: ContinuousDeployment
            tag: rc
            increment: None
            source-branches: [main]
            is-release-branch: true

          # Integration, so it carries -alpha and owns the minor increment.
          main:
            regex: ^main$
            mode: ContinuousDeployment
            tag: alpha
            increment: Minor
            source-branches: [release]
            tracks-release-branches: true

          feature:
            regex: ^features?[/-](?<BranchName>.+)
            mode: ContinuousDelivery
            tag: useBranchName
            increment: Inherit
            source-branches: [main]

          # Branches from production, not from main: branching from main would
          # drag every unreleased change into the hotfix.
          hotfix:
            regex: ^hotfix(es)?[/-](?<BranchName>.+)
            mode: ContinuousDelivery
            tag: hotfix
            increment: Patch
            source-branches: [release]
            is-release-branch: true

        """;

    private static string Monorepo(ScaffoldRequest request)
    {
        var builder = new StringBuilder();
        builder.AppendLine(Trunk().TrimEnd());
        builder.AppendLine();
        builder.AppendLine("# One file per component, each with its own tag-prefix. Without distinct");
        builder.AppendLine("# prefixes every component reads every other component's tags and they all");
        builder.AppendLine("# share a version, which defeats the point of versioning them separately.");

        foreach (var component in request.Components ?? [])
        {
            builder.AppendLine($"#   {component.Path}/GitVersion.yml  ->  tag-prefix: '{component.TagPrefix}'");
        }

        return builder.ToString();
    }

    /// <summary>The per-component file that sits inside a monorepo component.</summary>
    public static string ForComponent(ScaffoldComponent component) => $"""
        {Header()}
        #
        # Scoped to {component.Path}. The tag prefix is what keeps this component's
        # versions separate from its siblings'.
        mode: ContinuousDelivery
        tag-prefix: '{component.TagPrefix}'

        branches:
          main:
            regex: ^main$|^master$
            mode: ContinuousDelivery
            tag: ''
            increment: Patch
            is-mainline: true

        """;
}
