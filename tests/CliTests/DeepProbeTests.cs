namespace Plumb.Cli.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Plumb.AzureDevOps.Api.Versioning;

using Xunit;

/// <summary>
/// Tier 2 of the probe. The cases here are the ones tier 1 structurally cannot
/// see, because they only appear when the real call is made.
/// </summary>
public class DeepProbeTests
{
    private const string Collection = "DefaultCollection";
    private const string Project = "Test";

    /// <summary>
    /// The finding this tier exists for: 200, the version is advertised and
    /// accepted, and the body no longer fits the model.
    /// </summary>
    [Fact]
    public async Task A_body_that_does_not_fit_the_model_is_drift_not_success()
    {
        // Shaped like a plausible future response: "value" became an object
        // where our model expects an array.
        var probe = ProbeReturning(HttpStatusCode.OK, """{"count":1,"value":{"name":"Test"}}""");

        var result = await Single(probe, "projects.list");

        Assert.Equal(ProbeStatus.SchemaDrift, result.Status);
        Assert.Contains("does not fit", result.Detail);
    }

    /// <summary>
    /// Drift stops the search. Falling back to an older version that happens to
    /// parse would hide the fact that the version we would otherwise choose is
    /// broken — the report would say "ok" about a server that is not.
    /// </summary>
    [Fact]
    public async Task Drift_is_reported_rather_than_worked_around()
    {
        var spec = EndpointManifest.All.First(s => s.Id == "projects.list");
        Assert.True(spec.Versions.Count > 1, "this test needs an endpoint with fallbacks");

        var probe = ProbeReturning(HttpStatusCode.OK, """{"value":{"not":"an array"}}""");
        var result = await Single(probe, "projects.list");

        Assert.Equal(ProbeStatus.SchemaDrift, result.Status);
        Assert.Equal(spec.Versions[0], result.Selected);
    }

    [Fact]
    public async Task A_well_formed_response_is_ok()
    {
        var probe = ProbeReturning(HttpStatusCode.OK, """{"count":0,"value":[]}""");
        Assert.Equal(ProbeStatus.Ok, (await Single(probe, "projects.list")).Status);
    }

    [Fact]
    public async Task A_rejected_version_is_unsupported_not_failed()
    {
        var probe = ProbeReturning(
            HttpStatusCode.BadRequest,
            """{"message":"The requested REST API version 9.9 was outside the valid range","typeName":"VssVersionNotSupportedException"}""");

        Assert.Equal(ProbeStatus.Unsupported, (await Single(probe, "projects.list")).Status);
    }

    [Fact]
    public async Task Unauthorized_is_reported_as_itself()
    {
        var probe = ProbeReturning(HttpStatusCode.Unauthorized, "");
        Assert.Equal(ProbeStatus.Unauthorized, (await Single(probe, "projects.list")).Status);
    }

    /// <summary>
    /// A made-up identifier would produce a 404 indistinguishable from an absent
    /// endpoint, so those reads are skipped rather than guessed at.
    /// </summary>
    [Fact]
    public async Task Reads_needing_an_identifier_are_skipped_not_guessed()
    {
        var probe = ProbeReturning(HttpStatusCode.OK, """{"count":0,"value":[]}""");
        var result = await Single(probe, "git.repositories.get");

        Assert.Equal(ProbeStatus.Skipped, result.Status);
        Assert.Contains("cannot invent", result.Detail);
    }

    [Fact]
    public async Task Writes_are_skipped_without_the_two_flags()
    {
        var probe = ProbeReturning(HttpStatusCode.OK, """{"count":0,"value":[]}""");

        foreach (var id in new[] { "variablegroups.create", "variablegroups.update" })
        {
            var result = await Single(probe, id);
            Assert.Equal(ProbeStatus.Skipped, result.Status);
            Assert.Contains("--include-writes", result.Detail);
        }
    }

    /// <summary>
    /// Matched on the exception type names Azure DevOps returns, not on prose:
    /// the wording is localised and changes between generations.
    /// </summary>
    [Theory]
    [InlineData("""{"typeName":"VssVersionNotSupportedException"}""", true)]
    [InlineData("""{"message":"InvalidApiVersion"}""", true)]
    [InlineData("""{"message":"... was outside the valid range ..."}""", true)]
    [InlineData("""{"message":"Project information name is not valid for variable group"}""", false)]
    [InlineData("", false)]
    public void Distinguishes_a_rejected_version_from_a_rejected_request(string body, bool expected)
        => Assert.Equal(expected, DeepProbe.LooksLikeAVersionRejection(body));

    /// <summary>No write may be issued by the read-side probe, whatever it finds.</summary>
    [Fact]
    public async Task The_deep_probe_never_issues_a_write()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"count":0,"value":[]}""");
        var probe = new DeepProbe(new HttpClient(handler) { BaseAddress = new Uri("http://server") });

        await probe.RunAsync(Collection, Project);

        Assert.All(handler.Methods, m => Assert.Equal(HttpMethod.Get, m));
    }

    private static DeepProbe ProbeReturning(HttpStatusCode status, string body)
        => new(new HttpClient(new RecordingHandler(status, body))
        {
            BaseAddress = new Uri("http://server"),
        });

    private static async Task<ProbeResult> Single(DeepProbe probe, string endpointId)
        => (await probe.RunAsync(Collection, Project)).First(r => r.EndpointId == endpointId);

    private sealed class RecordingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<HttpMethod> Methods { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            this.Methods.Add(request.Method);
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
