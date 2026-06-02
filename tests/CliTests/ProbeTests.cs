namespace Plumb.Cli.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;

using Plumb.AzureDevOps.Api.Versioning;

using Xunit;

/// <summary>
/// Tier 1 of the probe, driven by the <c>OPTIONS</c> responses recorded from a
/// real server in <c>fixtures/onprem/</c>.
/// </summary>
/// <remarks>
/// Real server output rather than invented JSON, on purpose. A classifier tested
/// against JSON we wrote ourselves only proves we can read our own assumptions
/// back.
/// </remarks>
public class ProbeTests
{
    private static IReadOnlyList<ResourceDescriptor> Area(string area)
        => ApiVersionProbe.Parse(File.ReadAllText(FixturePath($"options-{area}.json")));

    private static string FixturePath(string name)
    {
        // Walk up to the repository root: the tests run from bin/, and the
        // fixtures are deliberately shared with the Go and Rust ports rather
        // than copied into this project.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "fixtures")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "fixtures", "onprem", name);
    }

    [Fact]
    public void Parses_the_recorded_options_response()
    {
        var resources = Area("distributedtask");

        Assert.NotEmpty(resources);
        Assert.Contains(resources, r => r.ResourceName == "variablegroups");
    }

    /// <summary>The server sends a UTF-8 BOM and System.Text.Json will not parse past it.</summary>
    [Fact]
    public void Tolerates_a_byte_order_mark()
        => Assert.Single(ApiVersionProbe.Parse(
            "﻿{\"count\":1,\"value\":[{\"resourceName\":\"projects\",\"releasedVersion\":\"7.1\"}]}"));

    [Fact]
    public void Selects_the_manifest_preference_the_server_supports()
    {
        var spec = EndpointManifest.All.First(s => s.Id == "variablegroups.list");
        var result = ProbeClassifier.Classify(spec, Area("distributedtask"));

        Assert.Equal(ProbeStatus.Ok, result.Status);
        Assert.Equal("7.1", result.Selected);
    }

    /// <summary>
    /// The pin must survive the probe. This endpoint is deliberately ordered with
    /// an older version first, because 7.1 rejects the request shape
    /// <c>VariableGroupUpdate</c> sends, and the probe must not "helpfully"
    /// upgrade it to the version the server released.
    /// </summary>
    [Fact]
    public void Honours_a_deliberate_pin_over_a_higher_released_version()
    {
        var spec = EndpointManifest.All.First(s => s.Id == "variablegroups.update");
        var result = ProbeClassifier.Classify(spec, Area("distributedtask"));

        Assert.Equal(ProbeStatus.Ok, result.Status);
        Assert.Equal("5.1-preview.1", result.Selected);
        Assert.Equal("7.1", result.Server?.ReleasedVersion);
    }

    /// <summary>
    /// D18: <c>releasedVersion 0.0</c> means advertised and unusable. Negotiating
    /// to <c>maxVersion</c> there produces a guaranteed failure that reads like a
    /// permissions problem.
    /// </summary>
    [Fact]
    public void An_unreleased_resource_is_never_selected()
    {
        var unreleased = new[]
        {
            new ResourceDescriptor
            {
                Area = "tokens", ResourceName = "Pats",
                MinVersion = "0.0", MaxVersion = "7.2", ReleasedVersion = "0.0",
            },
        };

        var spec = new EndpointSpec(
            "tokens.pats", "tokens", "Pats", HttpMethod.Get,
            "/_apis/tokens/pats$", CallKind.Read, ["7.1"]);

        var result = ProbeClassifier.Classify(spec, unreleased);

        Assert.Equal(ProbeStatus.NotReleased, result.Status);
        Assert.Null(result.Selected);
        Assert.Contains("7.2", result.Detail);
    }

    [Fact]
    public void A_resource_the_area_does_not_have_is_reported_absent()
    {
        var spec = new EndpointSpec(
            "nope.list", "core", "nonesuch", HttpMethod.Get,
            "/_apis/nonesuch$", CallKind.Read, ["7.1"]);

        Assert.Equal(ProbeStatus.NotFound, ProbeClassifier.Classify(spec, Area("core")).Status);
    }

    [Fact]
    public void An_unreadable_area_is_reported_not_guessed()
    {
        var spec = EndpointManifest.All.First();
        var result = ProbeClassifier.Classify(spec, null, ProbeStatus.Unauthorized);

        Assert.Equal(ProbeStatus.Unauthorized, result.Status);
        Assert.Null(result.Selected);
    }

    /// <summary>Every manifest endpoint must resolve against the recorded server.</summary>
    [Fact]
    public void Every_manifest_endpoint_resolves_against_the_recorded_server()
    {
        foreach (var spec in EndpointManifest.All)
        {
            var result = ProbeClassifier.Classify(spec, Area(spec.Area));
            Assert.True(
                result.Status == ProbeStatus.Ok,
                $"{spec.Id} was {result.Status}: {result.Detail}");
            Assert.NotNull(result.Selected);
        }
    }
}
