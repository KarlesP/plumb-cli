namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Text.Json.Serialization;

/// <summary>
/// One entry from <c>OPTIONS /_apis/{area}</c>: what the server says it supports
/// for a single resource on a single route.
/// </summary>
/// <remarks>
/// The three version fields are not interchangeable, and choosing the wrong one
/// is the trap this whole feature exists to avoid. <see cref="MaxVersion"/> is
/// the highest version the route will parse; <see cref="ReleasedVersion"/> is the
/// highest that is actually supported. A resource can advertise a max of 7.2 and
/// a released version of 0.0, meaning "present in the route table and refuses
/// every caller" — measured on <c>tokens/Pats</c>, which returns 403 even to a
/// collection administrator.
/// </remarks>
public sealed record ResourceDescriptor
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("area")]
    public string Area { get; init; } = string.Empty;

    [JsonPropertyName("resourceName")]
    public string ResourceName { get; init; } = string.Empty;

    [JsonPropertyName("routeTemplate")]
    public string RouteTemplate { get; init; } = string.Empty;

    [JsonPropertyName("minVersion")]
    public string MinVersion { get; init; } = string.Empty;

    [JsonPropertyName("maxVersion")]
    public string MaxVersion { get; init; } = string.Empty;

    /// <summary>Highest genuinely supported version. <c>0.0</c> means none.</summary>
    [JsonPropertyName("releasedVersion")]
    public string ReleasedVersion { get; init; } = string.Empty;

    /// <summary>
    /// <see langword="true"/> when the server advertises the resource but has
    /// released no version of it.
    /// </summary>
    public bool IsReleased => !string.IsNullOrEmpty(this.ReleasedVersion)
                              && this.ReleasedVersion != "0.0";
}

/// <summary>What tier 1 concluded about one manifest endpoint.</summary>
public enum ProbeStatus
{
    /// <summary>The server advertises a released version we can use.</summary>
    Ok,

    /// <summary>
    /// Advertised, but <c>releasedVersion</c> is <c>0.0</c>. Calling it fails
    /// regardless of credentials, so it is never negotiated to.
    /// </summary>
    NotReleased,

    /// <summary>The area answered, but nothing in it matches this endpoint's route.</summary>
    NotFound,

    /// <summary>The area could not be read at all — credentials or scope.</summary>
    Unauthorized,

    /// <summary>Transport error, timeout, or an unreadable response.</summary>
    Failed,

    /// <summary>
    /// The call succeeded and the body did not deserialize into our model.
    /// </summary>
    /// <remarks>
    /// The one tier 1 cannot see, and the one that bites: the server advertises
    /// the version, accepts the request, and returns a shape we can no longer
    /// read. Only issuing the real call finds it.
    /// </remarks>
    SchemaDrift,

    /// <summary>The server rejected the api-version itself.</summary>
    Unsupported,

    /// <summary>
    /// Not probed. Writes without both safety flags, and reads that need an
    /// identifier the probe has no way to invent.
    /// </summary>
    Skipped,
}

/// <summary>One row of the doctor matrix.</summary>
/// <param name="EndpointId">Manifest id, e.g. <c>variablegroups.list</c>.</param>
/// <param name="Status">What tier 1 concluded.</param>
/// <param name="Selected">
/// The version this endpoint will actually be called at, or <see langword="null"/>
/// when none is usable.
/// </param>
/// <param name="Server">What the server advertised, when it answered.</param>
/// <param name="Detail">Why, when the status is not <see cref="ProbeStatus.Ok"/>.</param>
public sealed record ProbeResult(
    string EndpointId,
    ProbeStatus Status,
    string? Selected,
    ResourceDescriptor? Server,
    string? Detail)
{
    public string Glyph => this.Status switch
    {
        ProbeStatus.Ok => "ok",
        ProbeStatus.NotReleased => "unreleased",
        ProbeStatus.SchemaDrift => "DRIFT",
        ProbeStatus.Unsupported => "unsupported",
        ProbeStatus.Skipped => "skipped",
        ProbeStatus.NotFound => "absent",
        ProbeStatus.Unauthorized => "denied",
        _ => "failed",
    };
}
