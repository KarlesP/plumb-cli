namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Probes the write endpoints by creating a throwaway variable group, updating
/// it, and deleting it again.
/// </summary>
/// <remarks>
/// <para>
/// Never runs by default. Probing a write means mutating something, and the only
/// honest way to test a write path is to perform one — so it requires both
/// <c>--include-writes</c> and an explicit <c>--scratch-project</c>. Two flags,
/// not one, because a single flag is easy to add to a script and forget, and the
/// second one forces the caller to name where the damage would go.
/// </para>
/// <para>
/// Everything it creates is named with a timestamp and deleted in a finally
/// block. A leftover group is still possible if the process dies mid-probe,
/// which is why the name says what it is.
/// </para>
/// </remarks>
public sealed class WriteProbe(HttpClient client)
{
    /// <summary>Prefix on every group this probe creates, so a leak is identifiable.</summary>
    public const string ScratchPrefix = "plumb-probe-";

    /// <summary>Creates, updates and deletes a scratch group, reporting each step.</summary>
    /// <param name="collection">Collection or organisation segment.</param>
    /// <param name="scratchProject">Project the throwaway group is created in.</param>
    public async Task<IReadOnlyList<ProbeResult>> RunAsync(
        string collection,
        string scratchProject,
        CancellationToken cancellationToken = default)
    {
        var results = new List<ProbeResult>();
        var name = ScratchPrefix + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");

        var projectId = await this.ResolveProjectAsync(collection, scratchProject, cancellationToken);
        if (projectId is null)
        {
            var detail = $"scratch project '{scratchProject}' not found in '{collection}'";
            return
            [
                new ProbeResult("variablegroups.create", ProbeStatus.NotFound, null, null, detail),
                new ProbeResult("variablegroups.update", ProbeStatus.NotFound, null, null, detail),
            ];
        }

        int? created = null;
        var createSpec = EndpointManifest.All.First(s => s.Id == "variablegroups.create");
        var updateSpec = EndpointManifest.All.First(s => s.Id == "variablegroups.update");

        try
        {
            var (createResult, id) = await this.CreateAsync(
                createSpec, collection, scratchProject, projectId, name, cancellationToken);
            results.Add(createResult);
            created = id;

            results.Add(id is null
                ? new ProbeResult(updateSpec.Id, ProbeStatus.Skipped, null, null,
                    "nothing was created, so there was nothing to update")
                : await this.UpdateAsync(
                    updateSpec, collection, scratchProject, projectId, name, id.Value, cancellationToken));
        }
        finally
        {
            if (created is not null)
            {
                await this.DeleteAsync(collection, projectId, created.Value, cancellationToken);
            }
        }

        return results;
    }

    private async Task<string?> ResolveProjectAsync(
        string collection, string project, CancellationToken cancellationToken)
    {
        try
        {
            var body = await client.GetStringAsync(
                $"/{collection}/_apis/projects?api-version=7.1", cancellationToken);

            using var doc = JsonDocument.Parse(body);
            foreach (var p in doc.RootElement.GetProperty("value").EnumerateArray())
            {
                if (p.GetProperty("name").GetString()?.Equals(project, StringComparison.OrdinalIgnoreCase) == true)
                {
                    return p.GetProperty("id").GetString();
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException)
        {
            // Treated as "not found": the caller reports it and probes nothing.
        }

        return null;
    }

    private async Task<(ProbeResult Result, int? Id)> CreateAsync(
        EndpointSpec spec,
        string collection,
        string project,
        string projectId,
        string name,
        CancellationToken cancellationToken)
    {
        foreach (var version in spec.Versions)
        {
            var payload = new
            {
                name,
                type = "Vsts",
                variables = new { probe = new { value = "delete me" } },
                variableGroupProjectReferences = new[]
                {
                    new { name, projectReference = new { id = projectId, name = project } },
                },
            };

            using var response = await client.PostAsJsonAsync(
                $"/{collection}/_apis/distributedtask/variablegroups?api-version={version}",
                payload, cancellationToken);

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetInt32();
                return (new ProbeResult(spec.Id, ProbeStatus.Ok, version, null, null), id);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (new ProbeResult(spec.Id, ProbeStatus.Unauthorized, version, null,
                    $"{(int)response.StatusCode} at {version}"), null);
            }

            // Keep trying older candidates: a 400 here is usually the request
            // shape this version wants, which an older one may not require.
            if (!DeepProbe.LooksLikeAVersionRejection(body) && version == spec.Versions[^1])
            {
                return (new ProbeResult(spec.Id, ProbeStatus.SchemaDrift, version, null,
                    $"{(int)response.StatusCode} at {version}: {Summarise(body)}"), null);
            }
        }

        return (new ProbeResult(spec.Id, ProbeStatus.Unsupported, null, null,
            "no candidate version was accepted"), null);
    }

    private async Task<ProbeResult> UpdateAsync(
        EndpointSpec spec,
        string collection,
        string project,
        string projectId,
        string name,
        int id,
        CancellationToken cancellationToken)
    {
        foreach (var version in spec.Versions)
        {
            var payload = new
            {
                name,
                type = "Vsts",
                variables = new { probe = new { value = "updated" } },
                variableGroupProjectReferences = new[]
                {
                    new { name, projectReference = new { id = projectId, name = project } },
                },
            };

            using var response = await client.PutAsJsonAsync(
                $"/{collection}/{project}/_apis/distributedtask/variablegroups/{id}?api-version={version}",
                payload, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return new ProbeResult(spec.Id, ProbeStatus.Ok, version, null, null);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new ProbeResult(spec.Id, ProbeStatus.Unauthorized, version, null,
                    $"{(int)response.StatusCode} at {version}");
            }

            if (!DeepProbe.LooksLikeAVersionRejection(body) && version == spec.Versions[^1])
            {
                return new ProbeResult(spec.Id, ProbeStatus.SchemaDrift, version, null,
                    $"{(int)response.StatusCode} at {version}: {Summarise(body)}");
            }
        }

        return new ProbeResult(spec.Id, ProbeStatus.Unsupported, null, null,
            "no candidate version was accepted");
    }

    private async Task DeleteAsync(
        string collection, string projectId, int id, CancellationToken cancellationToken)
    {
        try
        {
            // Best effort. A leaked group is named plumb-probe-<timestamp> so it
            // is obvious what it is and safe to remove by hand.
            using var _ = await client.DeleteAsync(
                $"/{collection}/_apis/distributedtask/variablegroups/{id}"
                + $"?projectIds={projectId}&api-version=7.1",
                cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
        }
    }

    private static string Summarise(string body)
    {
        try
        {
            var message = JsonDocument.Parse(body).RootElement.GetProperty("message").GetString();
            return message ?? body[..Math.Min(120, body.Length)];
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException)
        {
            return body[..Math.Min(120, body.Length)];
        }
    }
}
