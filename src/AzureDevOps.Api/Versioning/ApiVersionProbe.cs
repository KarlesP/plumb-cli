namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Tier 1 of the api-version probe: ask each area what it supports.
/// </summary>
/// <remarks>
/// <c>OPTIONS /_apis/{area}</c> returns every resource in the area with its
/// <c>minVersion</c>, <c>maxVersion</c> and <c>releasedVersion</c>. That is one
/// request per area — five for the whole manifest — and it is read-only: no real
/// query is issued and nothing is mutated. It is the default for that reason.
/// <para>
/// What it cannot see is a version the server advertises whose response body no
/// longer deserializes into our model. Catching that needs tier 2, which issues
/// the real calls.
/// </para>
/// </remarks>
public sealed class ApiVersionProbe(HttpClient client)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Probes every area the manifest mentions and classifies each endpoint.</summary>
    /// <param name="collection">Collection or organisation segment of the URL.</param>
    public async Task<IReadOnlyList<ProbeResult>> RunAsync(
        string collection, CancellationToken cancellationToken = default)
    {
        var areas = EndpointManifest.All.Select(s => s.Area).Distinct(StringComparer.OrdinalIgnoreCase);
        var reports = new Dictionary<string, (IReadOnlyList<ResourceDescriptor>? Resources, ProbeStatus? Failure)>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var area in areas)
        {
            reports[area] = await this.ReadAreaAsync(collection, area, cancellationToken);
        }

        return EndpointManifest.All
            .Select(spec =>
            {
                var (resources, failure) = reports[spec.Area];
                return ProbeClassifier.Classify(spec, resources, failure);
            })
            .ToList();
    }

    private async Task<(IReadOnlyList<ResourceDescriptor>? Resources, ProbeStatus? Failure)> ReadAreaAsync(
        string collection, string area, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Options, $"/{collection}/_apis/{area}");

            using var response = await client.SendAsync(request, cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (null, ProbeStatus.Unauthorized);
            }

            if (!response.IsSuccessStatusCode)
            {
                return (null, ProbeStatus.Failed);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return (Parse(body), null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return (null, ProbeStatus.Failed);
        }
    }

    /// <summary>
    /// Reads an <c>OPTIONS</c> body. Exposed so the recorded fixtures can drive
    /// the classifier with no server involved.
    /// </summary>
    public static IReadOnlyList<ResourceDescriptor> Parse(string json)
    {
        // The server sends a UTF-8 BOM on these responses and System.Text.Json
        // will not parse past it.
        var trimmed = json.TrimStart('﻿', ' ', '\r', '\n', '\t');

        var payload = JsonSerializer.Deserialize<OptionsResponse>(trimmed, Json);
        return payload?.Value ?? [];
    }

    private sealed record OptionsResponse(List<ResourceDescriptor>? Value);
}
