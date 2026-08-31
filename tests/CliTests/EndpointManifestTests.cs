namespace Plumb.Cli.Tests;

using System;
using System.Linq;
using System.Net.Http;

using Plumb.AzureDevOps.Api.Versioning;

using Xunit;

/// <summary>
/// The manifest and the version handler. Both exist because Refit bakes
/// api-version into a compile-time attribute, which a negotiated version cannot
/// live in.
/// </summary>
public class EndpointManifestTests
{
    /// <summary>
    /// D17. The same path resolves to different specs by method, because the
    /// live server floors the two variable-group routes differently: 3.1 for the
    /// project-scoped route, 5.2 for the organisation-scoped one.
    /// </summary>
    [Fact]
    public void Keyed_on_method_not_only_path()
    {
        const string path = "/DefaultCollection/_apis/distributedtask/variablegroups";

        Assert.Equal("variablegroups.list", EndpointManifest.Find(HttpMethod.Get, path)?.Id);
        Assert.Equal("variablegroups.create", EndpointManifest.Find(HttpMethod.Post, path)?.Id);
    }

    /// <summary>A specific route must win over the collection route it also matches.</summary>
    [Fact]
    public void Prefers_the_more_specific_route()
    {
        Assert.Equal(
            "variablegroups.get",
            EndpointManifest.Find(
                HttpMethod.Get,
                "/DefaultCollection/Test/_apis/distributedtask/variablegroups/42")?.Id);

        Assert.Equal(
            "variablegroups.update",
            EndpointManifest.Find(
                HttpMethod.Put,
                "/DefaultCollection/Test/_apis/distributedtask/variablegroups/42")?.Id);
    }

    [Fact]
    public void Unknown_requests_resolve_to_nothing()
        => Assert.Null(EndpointManifest.Find(HttpMethod.Get, "/DefaultCollection/_apis/tokens/pats"));

    [Fact]
    public void Every_id_is_unique()
        => Assert.Equal(
            EndpointManifest.All.Count,
            EndpointManifest.All.Select(spec => spec.Id).Distinct().Count());

    [Fact]
    public void Every_spec_offers_at_least_one_version()
        => Assert.All(EndpointManifest.All, spec => Assert.NotEmpty(spec.Versions));

    /// <summary>Writes must be identifiable, because the probe never writes by default.</summary>
    [Fact]
    public void Mutating_endpoints_are_marked_as_writes()
    {
        var writes = EndpointManifest.All.Where(s => s.Kind == CallKind.Write).Select(s => s.Id);
        Assert.Contains("variablegroups.create", writes);
        Assert.Contains("variablegroups.update", writes);

        Assert.All(
            EndpointManifest.All.Where(s => s.Method == HttpMethod.Get),
            spec => Assert.Equal(CallKind.Read, spec.Kind));
    }

    [Fact]
    public void Appends_the_version_when_there_is_no_query()
        => Assert.Equal(
            "http://host/_apis/projects?api-version=7.1",
            ApiVersionHandler.WithApiVersion(new Uri("http://host/_apis/projects"), "7.1").ToString());

    /// <summary>the prior toolset's baked-in versions have to lose to the manifest, not merge with it.</summary>
    [Fact]
    public void Replaces_an_existing_version()
        => Assert.Equal(
            "http://host/_apis/projects?api-version=7.1",
            ApiVersionHandler.WithApiVersion(
                new Uri("http://host/_apis/projects?api-version=5.1-preview.1"), "7.1").ToString());

    [Fact]
    public void Keeps_other_query_parameters()
    {
        var result = ApiVersionHandler.WithApiVersion(
            new Uri("http://host/_apis/projects?%24top=100"), "7.1").ToString();

        Assert.Contains("api-version=7.1", result);
        Assert.Contains("top=100", result);
    }

    [Fact]
    public void Policy_prefers_an_explicit_override()
    {
        var spec = EndpointManifest.All.First(s => s.Id == "projects.list");

        Assert.Equal(spec.PreferredVersion, new ApiVersionPolicy().Resolve(spec));
        Assert.Equal("5.1-preview.1", new ApiVersionPolicy("5.1-preview.1").Resolve(spec));
    }
}
