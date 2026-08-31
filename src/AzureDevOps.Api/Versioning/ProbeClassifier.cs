namespace Plumb.AzureDevOps.Api.Versioning;

using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Turns what a server advertised into a decision about each endpoint.
/// </summary>
/// <remarks>
/// Pure, and separate from the HTTP that feeds it, so it can be tested against
/// the recorded <c>OPTIONS</c> responses in <c>fixtures/onprem/</c> without a
/// server. That separation is the point: the classifier is where the judgement
/// lives, and judgement is what regresses silently.
/// </remarks>
public static class ProbeClassifier
{
    /// <summary>
    /// Classifies one endpoint against the resources its area reported.
    /// </summary>
    /// <param name="spec">The manifest entry.</param>
    /// <param name="area">
    /// Everything <c>OPTIONS /_apis/{area}</c> returned, or <see langword="null"/>
    /// when the area could not be read.
    /// </param>
    /// <param name="areaFailure">Why the area could not be read, if it could not.</param>
    public static ProbeResult Classify(
        EndpointSpec spec,
        IReadOnlyList<ResourceDescriptor>? area,
        ProbeStatus? areaFailure = null)
    {
        if (area is null)
        {
            return new ProbeResult(
                spec.Id, areaFailure ?? ProbeStatus.Failed, null, null,
                "the area could not be read");
        }

        // Matched on (area, resource), not on the route template: OPTIONS returns
        // one entry per resource with optional route segments, so a collection
        // pattern and an item pattern cannot both match the one template given.
        //
        // Several entries can share a resource name across different routes, with
        // different floors — variablegroups is project-scoped from 3.1 and
        // organisation-scoped from 5.2. The widest window is taken, and the
        // per-route floor stays the manifest's business.
        var matches = area
            .Where(r => r.ResourceName.Equals(spec.ResourceName, System.StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count == 0)
        {
            return new ProbeResult(
                spec.Id, ProbeStatus.NotFound, null, null,
                $"no resource named '{spec.ResourceName}' in area '{spec.Area}'");
        }

        var released = matches.Where(r => r.IsReleased).ToList();
        if (released.Count == 0)
        {
            // Advertised with releasedVersion 0.0. maxVersion may look generous
            // and is unusable; negotiating to it produces a guaranteed failure
            // that reads like a permissions problem.
            var best = matches[0];
            return new ProbeResult(
                spec.Id, ProbeStatus.NotReleased, null, best,
                $"advertised up to {best.MaxVersion} but releasedVersion is {best.ReleasedVersion}");
        }

        // Ordered by the manifest's preference, not by version value. Sorting
        // numerically here would quietly override a deliberate pin: if the
        // project-scoped route accepts our pinned 5.1-preview.1 and the
        // organisation-scoped one only reaches 6.0, picking the higher number
        // reintroduces exactly the version the pin exists to avoid.
        var chosen = released
            .Select(r => (Resource: r, Version: Choose(spec, r)))
            .Where(x => x.Version is not null)
            .OrderBy(x => spec.Versions.ToList().IndexOf(x.Version!))
            .FirstOrDefault();

        if (chosen.Version is null)
        {
            var r = released[0];
            return new ProbeResult(
                spec.Id, ProbeStatus.NotFound, null, r,
                $"server supports {r.MinVersion}-{r.ReleasedVersion}, "
                + $"none of our candidates ({string.Join(", ", spec.Versions)}) fits");
        }

        return new ProbeResult(spec.Id, ProbeStatus.Ok, chosen.Version, chosen.Resource, null);
    }

    /// <summary>
    /// The highest candidate version this resource will accept.
    /// </summary>
    /// <remarks>
    /// Bounded by <c>releasedVersion</c>, never by <c>maxVersion</c>, and taken in
    /// the manifest's own preference order rather than numerically: an endpoint
    /// whose list is deliberately ordered with an older version first — because a
    /// newer one rejects our request shape — must keep that order.
    /// </remarks>
    private static string? Choose(EndpointSpec spec, ResourceDescriptor resource)
    {
        if (!ApiVersion.TryParse(resource.MinVersion, out var min)
            || !ApiVersion.TryParse(resource.ReleasedVersion, out var max))
        {
            return null;
        }

        foreach (var candidate in spec.Versions)
        {
            if (ApiVersion.TryParse(candidate, out var v) && v >= min && v <= max)
            {
                return candidate;
            }
        }

        return null;
    }

    private static ApiVersion Parse(string value)
        => ApiVersion.TryParse(value, out var v) ? v : default;
}
