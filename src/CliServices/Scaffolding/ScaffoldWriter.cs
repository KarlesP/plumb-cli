namespace Plumb.CliServices.Scaffolding;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

/// <summary>What happened, or would happen, to one file.</summary>
public enum WriteOutcome
{
    /// <summary>Did not exist. Written.</summary>
    Created,

    /// <summary>Existed with different content. Replaced.</summary>
    Overwritten,

    /// <summary>Existed with identical content. Left alone.</summary>
    Unchanged,

    /// <summary>Existed with different content, and nothing authorised replacing it.</summary>
    WouldOverwrite,
}

/// <param name="File">The file.</param>
/// <param name="Outcome">What happened to it.</param>
public sealed record WriteResult(GeneratedFile File, WriteOutcome Outcome);

/// <summary>
/// Writes a plan to disk, or reports what writing it would do.
/// </summary>
/// <remarks>
/// Separate from the providers so they stay pure. All the caution lives here:
/// the providers cannot destroy anything, and this is the only place that can.
/// </remarks>
public static class ScaffoldWriter
{
    /// <summary>
    /// Applies a plan.
    /// </summary>
    /// <param name="root">Directory to write into.</param>
    /// <param name="files">The plan.</param>
    /// <param name="dryRun">Report only; touch nothing.</param>
    /// <param name="overwrite">Permission to replace files that already differ.</param>
    /// <remarks>
    /// A file whose content already matches is <see cref="WriteOutcome.Unchanged"/>
    /// rather than an overwrite, so re-running after adding one component does not
    /// demand permission to rewrite files it is not changing.
    /// </remarks>
    public static IReadOnlyList<WriteResult> Apply(
        string root,
        IReadOnlyList<GeneratedFile> files,
        bool dryRun,
        bool overwrite)
    {
        var results = new List<WriteResult>();

        foreach (var file in files)
        {
            var path = Resolve(root, file.Path);
            var existing = File.Exists(path) ? File.ReadAllText(path) : null;

            var outcome =
                existing is null ? WriteOutcome.Created
                : existing == file.Content ? WriteOutcome.Unchanged
                : overwrite ? WriteOutcome.Overwritten
                : WriteOutcome.WouldOverwrite;

            // Nothing is written on a dry run, and nothing is written when a
            // single file would be clobbered without permission: a partial
            // scaffold is worse than none, because the half that succeeded is
            // indistinguishable from a deliberate configuration.
            if (!dryRun && outcome is WriteOutcome.Created or WriteOutcome.Overwritten)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file.Content);
            }

            results.Add(new WriteResult(file, outcome));
        }

        return results;
    }

    /// <summary>Whether a plan would replace anything the caller did not authorise.</summary>
    public static bool WouldClobber(IReadOnlyList<WriteResult> results)
        => results.Any(r => r.Outcome == WriteOutcome.WouldOverwrite);

    /// <summary>
    /// Resolves a generated path under the root, refusing to escape it.
    /// </summary>
    /// <remarks>
    /// The paths come from our own providers today, so this is belt and braces —
    /// but a component path is caller-supplied and reaches the file system
    /// through here, and a scaffolder that can write outside the directory it was
    /// pointed at is a bad surprise.
    /// </remarks>
    internal static string Resolve(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        var rooted = Path.GetFullPath(root);

        if (!full.StartsWith(rooted, StringComparison.Ordinal))
        {
            throw new ScaffoldPathException(relative);
        }

        return full;
    }
}

/// <summary>A generated path pointed outside the target directory.</summary>
public sealed class ScaffoldPathException(string path)
    : Plumb.AzureDevOps.Api.PlumbException(
        $"refusing to write '{path}': it resolves outside the target directory.");
