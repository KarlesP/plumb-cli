namespace Plumb.Cli.Tests;

using System;
using System.IO;
using System.Linq;
using System.Reflection;

using Plumb.CliServices.Scaffolding;

using Xunit;

/// <summary>
/// The provider layer. Every test here runs offline, which is the design being
/// checked as much as the output: a provider that needed a network or a
/// credential would make <c>--dry-run</c> impossible and these tests slow and
/// flaky.
/// </summary>
public class ScaffoldingTests
{
    [Fact]
    public void All_three_providers_emit_for_the_same_request()
    {
        foreach (var provider in RepoProviders.All)
        {
            var request = new ScaffoldRequest(BranchStrategy.GitFlow, provider.Name);
            var files = Scaffolder.Plan(request);

            Assert.Contains(files, f => f.Path == "GitVersion.yml");
            Assert.True(files.Count >= 3, $"{provider.Name} emitted only {files.Count} files");
            Assert.All(files, f => Assert.False(string.IsNullOrWhiteSpace(f.Content)));
        }
    }

    [Fact]
    public void An_unknown_provider_names_the_ones_that_exist()
    {
        var ex = Assert.Throws<UnknownProviderException>(
            () => Scaffolder.Plan(new ScaffoldRequest(BranchStrategy.Trunk, "bitbucket")));

        Assert.Contains("bitbucket", ex.Message);
        foreach (var name in RepoProviders.Names)
        {
            Assert.Contains(name, ex.Message);
        }
    }

    /// <summary>
    /// D12. The providers are pure functions of their request, so no type in the
    /// scaffolding namespace may hold an HTTP client. Asserting on the shape
    /// rather than on behaviour catches the mistake when it is introduced rather
    /// than when a test happens to exercise it.
    /// </summary>
    [Fact]
    public void Nothing_in_the_provider_layer_can_open_a_socket()
    {
        var offenders = typeof(IRepoProvider).Assembly
            .GetTypes()
            .Where(t => t.Namespace == typeof(IRepoProvider).Namespace)
            .SelectMany(t => t
                .GetFields(BindingFlags.Instance | BindingFlags.Static
                           | BindingFlags.Public | BindingFlags.NonPublic)
                .Select(f => (Type: t, Member: f.Name, f.FieldType)))
            .Where(x => x.FieldType.Namespace?.StartsWith("System.Net", StringComparison.Ordinal) == true)
            .Select(x => $"{x.Type.Name}.{x.Member}")
            .ToList();

        Assert.True(offenders.Count == 0, "provider layer holds networking types: " + string.Join(", ", offenders));
    }

    [Fact]
    public void The_same_request_always_produces_the_same_files()
    {
        var request = new ScaffoldRequest(BranchStrategy.GitFlow, "github");

        var first = Scaffolder.Plan(request);
        var second = Scaffolder.Plan(request);

        Assert.Equal(
            first.Select(f => (f.Path, f.Content)),
            second.Select(f => (f.Path, f.Content)));
    }

    [Theory]
    [InlineData(BranchStrategy.Trunk, "main")]
    [InlineData(BranchStrategy.GitFlow, "release/prod")]
    public void The_strategy_drives_the_versioning_configuration(BranchStrategy strategy, string expected)
    {
        var yml = Scaffolder.Plan(new ScaffoldRequest(strategy, "github"))
            .First(f => f.Path == "GitVersion.yml").Content;

        Assert.Contains(expected, yml);

        // v5 vocabulary, because the emitted pipelines pin GitVersion 5.
        // Comments are stripped first: the generated header explains the v5/v6
        // difference and therefore mentions both spellings, which would make a
        // naive search find the very words it is checking are absent.
        var settings = string.Join(
            '\n',
            yml.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));

        Assert.Contains("tag:", settings);
        Assert.DoesNotContain("label:", settings);
        Assert.DoesNotContain("deployment-mode:", settings);
        Assert.DoesNotContain("is-main-branch:", settings);
    }

    /// <summary>
    /// Someone with a working versioning configuration should not have to
    /// re-express it in our vocabulary to use the rest of this.
    /// </summary>
    [Fact]
    public void A_supplied_gitversion_is_used_verbatim()
    {
        const string theirs = "# hand written\nmode: Mainline\n";
        var files = Scaffolder.Plan(
            new ScaffoldRequest(BranchStrategy.GitFlow, "github", CustomGitVersion: theirs));

        Assert.Equal(theirs, files.First(f => f.Path == "GitVersion.yml").Content);
    }

    /// <summary>
    /// Without a path filter, one component's change rebuilds every component.
    /// </summary>
    [Theory]
    [InlineData("github", ".github/workflows/build.yml")]
    [InlineData("azdo", "azure-pipelines.yml")]
    [InlineData("gitlab", ".gitlab-ci.yml")]
    public void Monorepo_pipelines_filter_on_component_paths(string provider, string pipeline)
    {
        var request = new ScaffoldRequest(
            BranchStrategy.Monorepo, provider,
            [new ScaffoldComponent("services/api", "api-v"), new ScaffoldComponent("apps/web", "web-v")]);

        var files = Scaffolder.Plan(request);
        var content = files.First(f => f.Path == pipeline).Content;

        Assert.Contains("services/api", content);
        Assert.Contains("apps/web", content);
    }

    /// <summary>
    /// Each component needs its own tag prefix, or every component reads every
    /// other component's tags and they all share one version.
    /// </summary>
    [Fact]
    public void Each_monorepo_component_gets_its_own_versioning_file()
    {
        var files = Scaffolder.Plan(new ScaffoldRequest(
            BranchStrategy.Monorepo, "github",
            [new ScaffoldComponent("services/api", "api-v"), new ScaffoldComponent("apps/web", "web-v")]));

        var api = files.First(f => f.Path == "services/api/GitVersion.yml").Content;
        var web = files.First(f => f.Path == "apps/web/GitVersion.yml").Content;

        Assert.Contains("tag-prefix: 'api-v'", api);
        Assert.Contains("tag-prefix: 'web-v'", web);
    }

    /// <summary>
    /// GitVersion cannot compute anything from a shallow clone, and every host
    /// shallow-clones by default. Forgetting this is the most common way a
    /// correct configuration fails.
    /// </summary>
    [Theory]
    [InlineData("github", ".github/workflows/build.yml", "fetch-depth: 0")]
    [InlineData("azdo", "azure-pipelines.yml", "fetchDepth: 0")]
    [InlineData("gitlab", ".gitlab-ci.yml", "GIT_DEPTH: 0")]
    public void Every_pipeline_asks_for_full_history(string provider, string path, string expected)
    {
        var content = Scaffolder.Plan(new ScaffoldRequest(BranchStrategy.Trunk, provider))
            .First(f => f.Path == path).Content;

        Assert.Contains(expected, content);
    }

    /// <summary>
    /// The v5-to-v6 rename inverted the meaning of ContinuousDelivery, so an
    /// unpinned task produces different versions from identical history.
    /// </summary>
    [Fact]
    public void Every_pipeline_pins_the_gitversion_major_version()
    {
        foreach (var provider in RepoProviders.All)
        {
            var pipeline = Scaffolder.Plan(new ScaffoldRequest(BranchStrategy.Trunk, provider.Name))
                .Single(f => f.Path.EndsWith(".yml", StringComparison.Ordinal)
                             && !f.Path.EndsWith("GitVersion.yml", StringComparison.Ordinal));

            Assert.Contains(GitVersionGenerator.GitVersionMajor, pipeline.Content);
        }
    }

    [Fact]
    public void Emitted_paths_are_relative_and_forward_slashed()
    {
        var files = Scaffolder.Plan(new ScaffoldRequest(
            BranchStrategy.Monorepo, "github", [new ScaffoldComponent("services/api", "api-v")]));

        Assert.All(files, f =>
        {
            Assert.DoesNotContain('\\', f.Path);
            Assert.False(Path.IsPathRooted(f.Path), $"{f.Path} is absolute");
            Assert.DoesNotContain("..", f.Path);
        });
    }
}
