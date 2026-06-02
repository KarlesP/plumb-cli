namespace Plumb.CliServices.Scaffolding;

using System.Collections.Generic;

/// <summary>Which branching model a repository is being wired for.</summary>
public enum BranchStrategy
{
    /// <summary>One long-lived branch, short-lived branches off it.</summary>
    Trunk,

    /// <summary>Integration, staging and production branches, promoted forward.</summary>
    GitFlow,

    /// <summary>Several independently versioned components in one repository.</summary>
    Monorepo,
}

/// <summary>One component of a monorepo.</summary>
/// <param name="Path">Directory, relative to the repository root.</param>
/// <param name="TagPrefix">
/// Tag prefix that isolates this component's versions. Without one, every
/// component reads every other component's tags and they all share a version.
/// </param>
public sealed record ScaffoldComponent(string Path, string TagPrefix);

/// <summary>Everything a provider needs to emit files. No I/O, no credentials.</summary>
/// <param name="Strategy">Branching model.</param>
/// <param name="Provider">Host the pipeline is written for.</param>
/// <param name="Components">Monorepo components. Empty for the other strategies.</param>
/// <param name="CustomGitVersion">
/// A caller-supplied <c>GitVersion.yml</c>, used verbatim instead of generating
/// one. Someone with a working versioning configuration should not have to
/// re-express it in our vocabulary to use the rest of this.
/// </param>
public sealed record ScaffoldRequest(
    BranchStrategy Strategy,
    string Provider,
    IReadOnlyList<ScaffoldComponent>? Components = null,
    string? CustomGitVersion = null);

/// <summary>A file a provider would write.</summary>
/// <param name="Path">Relative to the repository root, forward slashes.</param>
/// <param name="Content">The whole file.</param>
/// <remarks>
/// Returned rather than written. That is what makes <c>--dry-run</c> free, keeps
/// the providers pure functions, and lets the tests compare against checked-in
/// snapshots instead of poking at a temporary directory.
/// </remarks>
public sealed record GeneratedFile(string Path, string Content);
