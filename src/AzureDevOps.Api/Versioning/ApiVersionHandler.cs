namespace Plumb.AzureDevOps.Api.Versioning;

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

/// <summary>
/// Puts the api-version on every outgoing request, from the manifest rather than
/// from a compile-time attribute.
/// </summary>
/// <remarks>
/// <para>
/// Refit bakes <c>api-version</c> into the route attribute, which is a constant.
/// A negotiated version cannot live there, so version selection moves here and
/// the attribute values stop mattering. This handler rewrites an existing
/// <c>api-version</c> parameter and appends one where there is none — the prior toolset
/// sent no version at all on its GETs, which left the server free to pick.
/// </para>
/// <para>
/// A request the manifest does not describe is passed through untouched rather
/// than guessed at. Silently applying some default version to an unknown call is
/// how you get a 400 that looks like a bug in the caller.
/// </para>
/// </remarks>
public sealed class ApiVersionHandler(
    ApiVersionPolicy policy, TextWriter? report = null) : DelegatingHandler
{
    private readonly HashSet<string> reported = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri;
        if (uri is not null)
        {
            var spec = EndpointManifest.Find(request.Method, uri.AbsolutePath);
            if (spec is not null)
            {
                var version = policy.Resolve(spec);
                request.RequestUri = WithApiVersion(uri, version);
                this.Report(spec, version);
            }
            else
            {
                this.ReportUnknown(request.Method, uri.AbsolutePath);
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Replaces or appends the <c>api-version</c> query parameter, leaving every
    /// other parameter alone.
    /// </summary>
    public static Uri WithApiVersion(Uri uri, string version)
    {
        var builder = new UriBuilder(uri);
        var query = HttpUtility.ParseQueryString(builder.Query);
        query["api-version"] = version;
        builder.Query = query.ToString();
        return builder.Uri;
    }

    /// <summary>
    /// One line per distinct endpoint, not per request. A paged search issues a
    /// request per page and repeating the same line for each is noise.
    /// </summary>
    private void Report(EndpointSpec spec, string version)
    {
        if (report is null || !this.reported.Add(spec.Id))
        {
            return;
        }

        report.WriteLine($"api-version  {spec.Id,-28} {version,-16} {spec.Method.Method} ({spec.Kind})");
    }

    private void ReportUnknown(HttpMethod method, string path)
    {
        if (report is null || !this.reported.Add($"{method}:{path}"))
        {
            return;
        }

        report.WriteLine($"api-version  {"(not in manifest)",-28} {"pass-through",-16} {method.Method} {path}");
    }
}

/// <summary>
/// Decides which version an endpoint is called at.
/// </summary>
/// <remarks>
/// Three sources, in order: an explicit <c>--api-version</c>, then a cached
/// probe result for this server, then the manifest's own preference.
/// <para>
/// The cache comes before the manifest because the manifest lists what we are
/// willing to send and the probe records what this particular server actually
/// released. Those differ across server generations, which is the reason the
/// probe exists.
/// </para>
/// </remarks>
public sealed class ApiVersionPolicy(
    string? overrideVersion = null,
    IReadOnlyDictionary<string, string>? cached = null)
{
    /// <summary>The version this request should carry.</summary>
    public string Resolve(EndpointSpec spec)
    {
        if (overrideVersion is not null)
        {
            return overrideVersion;
        }

        return cached is not null && cached.TryGetValue(spec.Id, out var negotiated)
            ? negotiated
            : spec.PreferredVersion;
    }
}
