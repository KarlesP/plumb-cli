namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>What a probe concluded, as written to disk.</summary>
/// <param name="Server">Host the probe ran against. One file per host.</param>
/// <param name="ProbedAt">When, so a stale cache is recognisable.</param>
/// <param name="Versions">Endpoint id to the version chosen for it.</param>
public sealed record CachedVersions(
    [property: JsonPropertyName("server")] string Server,
    [property: JsonPropertyName("probedAt")] DateTimeOffset ProbedAt,
    [property: JsonPropertyName("versions")] Dictionary<string, string> Versions);

/// <summary>
/// Stores probe results per server, so the version negotiation survives between
/// invocations.
/// </summary>
/// <remarks>
/// One file per host, because two servers are routinely different generations —
/// the whole reason the probe exists. Keying the cache on anything coarser would
/// let one server's answers be used against another's.
/// <para>
/// Every failure here is swallowed and treated as a cache miss. A cache is an
/// optimisation: an unreadable or corrupt file must cost a probe, never a failed
/// command.
/// </para>
/// </remarks>
public sealed class VersionCache(string? directory = null)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string root = directory ?? DefaultDirectory();

    /// <summary><c>%APPDATA%\plumb\versions</c>, or <c>~/.config/plumb/versions</c>.</summary>
    public static string DefaultDirectory() => Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.Create),
        "plumb",
        "versions");

    public string PathFor(string server) => Path.Combine(this.root, FileNameFor(server) + ".json");

    /// <summary>
    /// A file name that identifies the host and survives a file system.
    /// </summary>
    /// <remarks>
    /// A URL contains characters no file system accepts, and two servers can
    /// differ only in port. Both parts are kept and everything unsafe is replaced
    /// rather than dropped, so <c>host:8080</c> and <c>host</c> cannot collide.
    /// </remarks>
    public static string FileNameFor(string server)
    {
        var host = Uri.TryCreate(server, UriKind.Absolute, out var uri)
            ? uri.IsDefaultPort ? uri.Host : $"{uri.Host}_{uri.Port}"
            : server;

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            host = host.Replace(c, '_');
        }

        return host.Replace(':', '_');
    }

    /// <summary>Reads the cache, or <see langword="null"/> on any miss.</summary>
    public CachedVersions? Read(string server)
    {
        try
        {
            var path = this.PathFor(server);
            return File.Exists(path)
                ? JsonSerializer.Deserialize<CachedVersions>(File.ReadAllText(path), Json)
                : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // A cache is an optimisation. Losing it costs a probe, not a command.
            return null;
        }
    }

    /// <summary>Writes the cache. Returns whether it was written.</summary>
    public bool Write(string server, IReadOnlyList<ProbeResult> results)
    {
        try
        {
            Directory.CreateDirectory(this.root);

            var versions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var r in results)
            {
                // Only usable answers are cached. Caching a failure would make a
                // transient outage look like a permanent verdict on the next run.
                if (r is { Status: ProbeStatus.Ok, Selected: not null })
                {
                    versions[r.EndpointId] = r.Selected;
                }
            }

            var payload = new CachedVersions(server, DateTimeOffset.UtcNow, versions);
            File.WriteAllText(this.PathFor(server), JsonSerializer.Serialize(payload, Json));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Deletes the cache for one server. Returns whether a file was removed.</summary>
    public bool Clear(string server)
    {
        try
        {
            var path = this.PathFor(server);
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
