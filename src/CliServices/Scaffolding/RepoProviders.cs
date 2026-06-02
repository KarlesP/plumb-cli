namespace Plumb.CliServices.Scaffolding;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Emits the files a repository needs for a branching strategy on one host.
/// </summary>
/// <remarks>
/// Deliberately thin: a provider returns files and makes no API calls. It needs
/// no credentials, opens no socket, and is a pure function of its request — which
/// is what makes <c>--dry-run</c> free and the tests snapshot comparisons rather
/// than trips to a temporary directory.
/// <para>
/// Creating repositories and setting branch protection through each host's API is
/// deliberately not here. That is a different job with different failure modes,
/// and mixing it in would make the whole layer need auth.
/// </para>
/// </remarks>
public interface IRepoProvider
{
    /// <summary>Identifier used by <c>--provider</c>.</summary>
    string Name { get; }

    /// <summary>The files this host needs. Paths are relative, forward-slashed.</summary>
    IEnumerable<GeneratedFile> Emit(ScaffoldRequest request);
}

/// <summary>Finds a provider by name.</summary>
public static class RepoProviders
{
    public static IReadOnlyList<IRepoProvider> All { get; } =
    [
        new AzureDevOpsProvider(),
        new GitHubProvider(),
        new GitLabProvider(),
    ];

    public static IReadOnlyList<string> Names { get; } = [.. All.Select(p => p.Name)];

    /// <summary>The provider called <paramref name="name"/>, or null.</summary>
    public static IRepoProvider? Find(string name)
        => All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The branches a strategy expects, for the branch-protection files.
    /// </summary>
    internal static IReadOnlyList<string> ProtectedBranches(BranchStrategy strategy) => strategy switch
    {
        BranchStrategy.GitFlow => ["main", "develop", "release/prod"],
        _ => ["main"],
    };

    /// <summary>
    /// Paths a monorepo pipeline should filter on, so one component's change does
    /// not rebuild every component.
    /// </summary>
    internal static IReadOnlyList<string> ComponentPaths(ScaffoldRequest request)
        => [.. (request.Components ?? []).Select(c => c.Path)];
}
