namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Plumb.AzureDevOps.Api.Models;

/// <summary>One read the deep probe knows how to issue for real.</summary>
/// <param name="EndpointId">Manifest id.</param>
/// <param name="Path">Path builder, given the collection and a project.</param>
/// <param name="ResponseType">
/// The model the body must deserialize into. This is what makes drift visible:
/// a 200 that will not parse into the type we actually use is a failure, and
/// nothing but attempting the parse can tell you so.
/// </param>
public sealed record DeepProbeTarget(
    string EndpointId,
    Func<string, string, string> Path,
    Type ResponseType);

/// <summary>
/// Tier 2: issue the real calls and see what comes back.
/// </summary>
/// <remarks>
/// <para>
/// Tier 1 reads what a server claims. This reads what it does. The gap between
/// those is <see cref="ProbeStatus.SchemaDrift"/>: a version the server
/// advertises and accepts, whose body no longer fits the model — which no amount
/// of asking can reveal.
/// </para>
/// <para>
/// Slower and noisier than tier 1, so it is opt-in behind <c>--deep</c>.
/// </para>
/// </remarks>
public sealed class DeepProbe(HttpClient client)
{
    /// <summary>
    /// The reads that can be issued knowing only a collection and a project.
    /// </summary>
    /// <remarks>
    /// Everything else in the manifest needs an identifier — a repository, a tag,
    /// a work item — that the probe has no way to invent. Those report
    /// <see cref="ProbeStatus.Skipped"/> rather than being guessed at, because a
    /// 404 from a made-up id would look exactly like an endpoint that is absent.
    /// </remarks>
    public static readonly IReadOnlyList<DeepProbeTarget> Targets =
    [
        new("projects.list",
            (collection, _) => $"/{collection}/_apis/projects",
            typeof(Result<Project>)),

        new("variablegroups.list",
            (collection, project) => $"/{collection}/{project}/_apis/distributedtask/variablegroups",
            typeof(Result<VariableGroup>)),

        new("git.repositories.list",
            (collection, project) => $"/{collection}/{project}/_apis/git/repositories",
            typeof(Result<Repository>)),
    ];

    /// <summary>Probes every candidate version of every probeable read.</summary>
    /// <param name="collection">Collection or organisation segment.</param>
    /// <param name="project">A project to read from.</param>
    public async Task<IReadOnlyList<ProbeResult>> RunAsync(
        string collection, string project, CancellationToken cancellationToken = default)
    {
        var results = new List<ProbeResult>();

        foreach (var spec in EndpointManifest.All)
        {
            var target = Targets.FirstOrDefault(t => t.EndpointId == spec.Id);

            if (target is null)
            {
                results.Add(new ProbeResult(
                    spec.Id,
                    spec.Kind == CallKind.Write ? ProbeStatus.Skipped : ProbeStatus.Skipped,
                    null, null,
                    spec.Kind == CallKind.Write
                        ? "writes are not probed without --include-writes and --scratch-project"
                        : "needs an identifier the probe cannot invent"));
                continue;
            }

            results.Add(await this.ProbeAsync(spec, target, collection, project, cancellationToken));
        }

        return results;
    }

    private async Task<ProbeResult> ProbeAsync(
        EndpointSpec spec,
        DeepProbeTarget target,
        string collection,
        string project,
        CancellationToken cancellationToken)
    {
        ProbeResult? firstFailure = null;

        // Manifest order, so a deliberate pin is tried before a higher version
        // the server would also accept.
        foreach (var version in spec.Versions)
        {
            var outcome = await this.TryAsync(target, collection, project, version, cancellationToken);

            if (outcome.Status == ProbeStatus.Ok)
            {
                return new ProbeResult(spec.Id, ProbeStatus.Ok, version, null, null);
            }

            // Drift is the finding, not a reason to keep looking. Reporting a
            // lower version that happens to parse would hide the fact that the
            // version we would otherwise have chosen is broken.
            if (outcome.Status == ProbeStatus.SchemaDrift)
            {
                return new ProbeResult(spec.Id, ProbeStatus.SchemaDrift, version, null, outcome.Detail);
            }

            firstFailure ??= new ProbeResult(spec.Id, outcome.Status, version, null, outcome.Detail);
        }

        return firstFailure ?? new ProbeResult(
            spec.Id, ProbeStatus.Failed, null, null, "no candidate versions configured");
    }

    private async Task<(ProbeStatus Status, string? Detail)> TryAsync(
        DeepProbeTarget target,
        string collection,
        string project,
        string version,
        CancellationToken cancellationToken)
    {
        try
        {
            var uri = $"{target.Path(collection, project)}?api-version={version}";
            using var response = await client.GetAsync(uri, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (ProbeStatus.Unauthorized, $"{(int)response.StatusCode} at {version}");
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return (ProbeStatus.NotFound, $"404 at {version}");
            }

            if (!response.IsSuccessStatusCode)
            {
                return (LooksLikeAVersionRejection(body) ? ProbeStatus.Unsupported : ProbeStatus.Failed,
                        $"{(int)response.StatusCode} at {version}");
            }

            // 2xx. The question is whether we can read it.
            try
            {
                var parsed = JsonSerializer.Deserialize(
                    body, target.ResponseType, AzDevOpsApiHelpers.SerializerOptions);

                return parsed is null
                    ? (ProbeStatus.SchemaDrift, $"{version} returned 200 and deserialized to null")
                    : (ProbeStatus.Ok, null);
            }
            catch (JsonException e)
            {
                return (ProbeStatus.SchemaDrift,
                        $"{version} returned 200, body does not fit {target.ResponseType.Name}: {e.Message}");
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return (ProbeStatus.Failed, e.Message);
        }
    }

    /// <summary>
    /// Whether a non-success body is the server refusing the version rather than
    /// refusing the request.
    /// </summary>
    /// <remarks>
    /// Matched on the exception type names Azure DevOps returns, not on prose:
    /// the wording is localised and changes between generations, the type names
    /// do not.
    /// </remarks>
    public static bool LooksLikeAVersionRejection(string body) =>
        body.Contains("VssVersionNotSupportedException", StringComparison.OrdinalIgnoreCase)
        || body.Contains("InvalidApiVersion", StringComparison.OrdinalIgnoreCase)
        || body.Contains("outside the valid range", StringComparison.OrdinalIgnoreCase);
}
