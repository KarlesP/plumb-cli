namespace Plumb.Cli.Tests;

using System;
using System.IO;
using System.Linq;

using Plumb.AzureDevOps.Api.Versioning;

using Xunit;

public class ApiVersionTests
{
    [Theory]
    [InlineData("7.1", 7, 1)]
    [InlineData("1.0", 1, 0)]
    [InlineData(" 6.0 ", 6, 0)]
    public void Parses_a_released_version(string text, int major, int minor)
    {
        Assert.True(ApiVersion.TryParse(text, out var v));
        Assert.Equal(new ApiVersion(major, minor, ApiVersion.Released), v);
        Assert.False(v.IsPreview);
    }

    [Theory]
    [InlineData("5.1-preview.1", 5, 1, 1)]
    [InlineData("6.1-preview.2", 6, 1, 2)]
    [InlineData("6.0-preview", 6, 0, 1)]
    public void Parses_a_preview(string text, int major, int minor, int preview)
    {
        Assert.True(ApiVersion.TryParse(text, out var v));
        Assert.Equal(new ApiVersion(major, minor, preview), v);
        Assert.True(v.IsPreview);
    }

    /// <summary>
    /// A preview sorts below its own release. Treating them as equal would let a
    /// preview satisfy a releasedVersion ceiling it does not meet.
    /// </summary>
    [Fact]
    public void A_preview_sorts_below_its_release()
    {
        Assert.True(Parse("5.1-preview.1") < Parse("5.1"));
        Assert.True(Parse("5.1-preview.1") < Parse("5.1-preview.2"));
        Assert.True(Parse("5.1") < Parse("6.0"));
        Assert.True(Parse("7.1") > Parse("6.1-preview.2"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-version")]
    public void Rejects_nonsense_without_throwing(string? text)
        => Assert.False(ApiVersion.TryParse(text, out _));

    private static ApiVersion Parse(string s)
    {
        Assert.True(ApiVersion.TryParse(s, out var v));
        return v;
    }
}

public class VersionCacheTests : IDisposable
{
    private readonly string dir = Path.Combine(
        Path.GetTempPath(), "plumb-cache-tests", Guid.NewGuid().ToString("n"));

    [Fact]
    public void Round_trips_what_was_probed()
    {
        var cache = new VersionCache(this.dir);
        var results = new[]
        {
            new ProbeResult("variablegroups.list", ProbeStatus.Ok, "7.1", null, null),
            new ProbeResult("variablegroups.update", ProbeStatus.Ok, "5.1-preview.1", null, null),
        };

        Assert.True(cache.Write("http://server", results));

        var read = cache.Read("http://server");
        Assert.NotNull(read);
        Assert.Equal("7.1", read!.Versions["variablegroups.list"]);
        Assert.Equal("5.1-preview.1", read.Versions["variablegroups.update"]);
    }

    /// <summary>
    /// Caching a failure would make a transient outage look like a permanent
    /// verdict on the next run.
    /// </summary>
    [Fact]
    public void Only_usable_answers_are_cached()
    {
        var cache = new VersionCache(this.dir);
        cache.Write("http://server",
        [
            new ProbeResult("good", ProbeStatus.Ok, "7.1", null, null),
            new ProbeResult("unreleased", ProbeStatus.NotReleased, null, null, "0.0"),
            new ProbeResult("denied", ProbeStatus.Unauthorized, null, null, null),
            new ProbeResult("broken", ProbeStatus.Failed, null, null, null),
        ]);

        var read = cache.Read("http://server");
        Assert.Equal(["good"], read!.Versions.Keys.ToArray());
    }

    [Fact]
    public void A_missing_cache_is_a_miss_not_an_error()
        => Assert.Null(new VersionCache(this.dir).Read("http://never-probed"));

    /// <summary>A corrupt file must cost a probe, never a failed command.</summary>
    [Fact]
    public void A_corrupt_cache_is_a_miss_not_an_error()
    {
        var cache = new VersionCache(this.dir);
        Directory.CreateDirectory(this.dir);
        File.WriteAllText(cache.PathFor("http://server"), "{ this is not json");

        Assert.Null(cache.Read("http://server"));
    }

    /// <summary>
    /// One file per host, and two servers can differ only by port. Collapsing
    /// them would use one server's answers against another's.
    /// </summary>
    [Fact]
    public void Servers_differing_only_by_port_do_not_collide()
        => Assert.NotEqual(
            VersionCache.FileNameFor("http://host:8080"),
            VersionCache.FileNameFor("http://host"));

    [Theory]
    [InlineData("https://dev.azure.com/org", "dev.azure.com")]
    [InlineData("http://10.0.0.10", "10.0.0.10")]
    public void Derives_a_file_name_from_the_host(string url, string expected)
        => Assert.Equal(expected, VersionCache.FileNameFor(url));

    [Fact]
    public void Clear_removes_the_file()
    {
        var cache = new VersionCache(this.dir);
        cache.Write("http://server", [new ProbeResult("x", ProbeStatus.Ok, "7.1", null, null)]);

        Assert.True(cache.Clear("http://server"));
        Assert.False(cache.Clear("http://server"));
        Assert.Null(cache.Read("http://server"));
    }

    public void Dispose()
    {
        if (Directory.Exists(this.dir))
        {
            Directory.Delete(this.dir, recursive: true);
        }
    }
}
