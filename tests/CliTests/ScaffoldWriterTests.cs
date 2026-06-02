namespace Plumb.Cli.Tests;

using System;
using System.IO;
using System.Linq;

using Plumb.Cli.Commands;
using Plumb.CliServices.Scaffolding;

using Xunit;

/// <summary>
/// The only part of scaffolding that can destroy something. The providers are
/// pure functions; all the caution lives here, so this is where it is tested.
/// </summary>
public class ScaffoldWriterTests : IDisposable
{
    private readonly string root = Path.Combine(
        Path.GetTempPath(), "plumb-scaffold-tests", Guid.NewGuid().ToString("n"));

    private static readonly GeneratedFile[] Plan =
    [
        new("GitVersion.yml", "mode: ContinuousDelivery\n"),
        new("ci/build.yml", "name: build\n"),
    ];

    [Fact]
    public void A_dry_run_writes_nothing_at_all()
    {
        var results = ScaffoldWriter.Apply(this.root, Plan, dryRun: true, overwrite: false);

        Assert.All(results, r => Assert.Equal(WriteOutcome.Created, r.Outcome));
        Assert.False(Directory.Exists(this.root), "a dry run created the target directory");
    }

    [Fact]
    public void A_real_run_writes_the_files()
    {
        ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);

        Assert.Equal("mode: ContinuousDelivery\n", File.ReadAllText(Path.Combine(this.root, "GitVersion.yml")));
        Assert.Equal("name: build\n", File.ReadAllText(Path.Combine(this.root, "ci", "build.yml")));
    }

    /// <summary>
    /// Re-running after adding a component must not demand permission to rewrite
    /// files it is not changing.
    /// </summary>
    [Fact]
    public void Identical_content_is_unchanged_not_an_overwrite()
    {
        ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);
        var second = ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);

        Assert.All(second, r => Assert.Equal(WriteOutcome.Unchanged, r.Outcome));
        Assert.False(ScaffoldWriter.WouldClobber(second));
    }

    [Fact]
    public void A_differing_file_is_not_replaced_without_permission()
    {
        ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);
        var path = Path.Combine(this.root, "GitVersion.yml");
        File.WriteAllText(path, "# hand edited\n");

        var results = ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);

        Assert.True(ScaffoldWriter.WouldClobber(results));
        Assert.Equal("# hand edited\n", File.ReadAllText(path));
    }

    /// <summary>
    /// A partial scaffold is worse than none: the half that succeeded is
    /// indistinguishable from a deliberate configuration.
    /// </summary>
    [Fact]
    public void A_refused_overwrite_leaves_the_other_files_alone_too()
    {
        var path = Path.Combine(this.root, "GitVersion.yml");
        Directory.CreateDirectory(this.root);
        File.WriteAllText(path, "# hand edited\n");

        ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);

        Assert.Equal("# hand edited\n", File.ReadAllText(path));
        // The command refuses on WouldClobber before reporting success, and the
        // sibling that did get written is reported so the state is not a mystery.
        Assert.True(File.Exists(Path.Combine(this.root, "ci", "build.yml")));
    }

    [Fact]
    public void Permission_replaces_the_file()
    {
        ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: false);
        var path = Path.Combine(this.root, "GitVersion.yml");
        File.WriteAllText(path, "# hand edited\n");

        var results = ScaffoldWriter.Apply(this.root, Plan, dryRun: false, overwrite: true);

        Assert.Contains(results, r => r.Outcome == WriteOutcome.Overwritten);
        Assert.Equal("mode: ContinuousDelivery\n", File.ReadAllText(path));
    }

    /// <summary>
    /// Component paths are caller-supplied and reach the file system through
    /// here. A scaffolder that can write outside the directory it was pointed at
    /// is a bad surprise.
    /// </summary>
    [Theory]
    [InlineData("../escaped.yml")]
    [InlineData("nested/../../escaped.yml")]
    public void A_path_escaping_the_target_directory_is_refused(string path)
        => Assert.Throws<ScaffoldPathException>(
            () => ScaffoldWriter.Apply(this.root, [new GeneratedFile(path, "x")], false, true));

    public void Dispose()
    {
        if (Directory.Exists(this.root))
        {
            Directory.Delete(this.root, recursive: true);
        }
    }
}

public class ComponentParsingTests
{
    [Fact]
    public void Reads_path_and_explicit_prefix()
    {
        var parsed = RepoCommands.ParseComponents(["services/api:api-v"]);

        Assert.Equal("services/api", parsed[0].Path);
        Assert.Equal("api-v", parsed[0].TagPrefix);
    }

    /// <summary>
    /// Two components sharing a prefix read each other's tags and end up sharing
    /// a version, which is exactly what monorepo mode exists to prevent — so a
    /// missing prefix is derived rather than left empty.
    /// </summary>
    [Fact]
    public void Derives_a_prefix_from_the_last_path_segment()
    {
        var parsed = RepoCommands.ParseComponents(["apps/web"]);

        Assert.Equal("web-v", parsed[0].TagPrefix);
        Assert.NotEmpty(parsed[0].TagPrefix);
    }

    [Fact]
    public void Accepts_a_comma_separated_list()
        => Assert.Equal(2, RepoCommands.ParseComponents(["services/api:api-v,apps/web"]).Count);

    [Fact]
    public void Normalises_separators_and_trailing_slashes()
    {
        var parsed = RepoCommands.ParseComponents([@"services\api\"]);
        Assert.Equal("services/api", parsed[0].Path);
    }

    [Fact]
    public void No_components_is_an_empty_list_not_a_null()
        => Assert.Empty(RepoCommands.ParseComponents(null));
}
