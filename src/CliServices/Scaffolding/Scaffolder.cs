namespace Plumb.CliServices.Scaffolding;

using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Assembles the full file set: the provider's files, plus the versioning
/// configuration that is the same whoever hosts the repository.
/// </summary>
public static class Scaffolder
{
    /// <summary>Everything the request would write. Nothing touches the disk.</summary>
    public static IReadOnlyList<GeneratedFile> Plan(ScaffoldRequest request)
    {
        var provider = RepoProviders.Find(request.Provider)
            ?? throw new UnknownProviderException(request.Provider);

        var files = new List<GeneratedFile>
        {
            new("GitVersion.yml", GitVersionGenerator.Generate(request)),
        };

        // Each monorepo component carries its own configuration, because the tag
        // prefix is what keeps its versions separate from its siblings'.
        foreach (var component in request.Components ?? [])
        {
            files.Add(new GeneratedFile(
                $"{component.Path}/GitVersion.yml",
                GitVersionGenerator.ForComponent(component)));
        }

        files.AddRange(provider.Emit(request));

        // Stable order, so a snapshot diff shows a content change rather than a
        // reordering.
        return [.. files.OrderBy(f => f.Path, System.StringComparer.Ordinal)];
    }
}

/// <summary>The requested provider does not exist.</summary>
public sealed class UnknownProviderException(string name)
    : Plumb.AzureDevOps.Api.PlumbException(
        $"unknown provider '{name}'. Known providers: {string.Join(", ", RepoProviders.Names)}.");
