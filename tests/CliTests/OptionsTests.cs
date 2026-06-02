namespace Plumb.Cli.Tests;

using Plumb.Cli;
using Plumb.Cli.Commands;
using Plumb.Cli.Tui;

using Serilog.Events;

using Xunit;

public class GlobalOptionsTests
{
    [Theory]
    [InlineData("d", LogEventLevel.Debug)]
    [InlineData("v", LogEventLevel.Verbose)]
    [InlineData("i", LogEventLevel.Information)]
    [InlineData("w", LogEventLevel.Warning)]
    [InlineData("e", LogEventLevel.Error)]
    [InlineData("f", LogEventLevel.Fatal)]
    public void VerbosityLettersMatchAlphaCli(string letter, LogEventLevel expected)
        => Assert.Equal(expected, GlobalOptions.ParseVerbosity(letter));

    [Fact]
    public void UnknownVerbosityIsRejected()
        => Assert.Throws<ArgumentException>(() => GlobalOptions.ParseVerbosity("x"));

    [Theory]
    // requested, explicitly set, is a tty, expected
    [InlineData("table", false, true, "table")]
    [InlineData("table", false, false, "json")]   // piped: fall back to json
    [InlineData("table", true, false, "table")]   // piped but asked for: respect it
    [InlineData("csv", true, false, "csv")]
    [InlineData("json", true, true, "json")]
    public void PipedOutputFallsBackToJsonUnlessAsked(
        string requested, bool explicitlySet, bool isTty, string expected)
        => Assert.Equal(expected, GlobalOptions.ResolveFormat(requested, explicitlySet, isTty));
}

public class CloneArgumentTests
{
    [Theory]
    [InlineData("IT/eBanking", "IT", "eBanking")]
    [InlineData(" IT / eBanking ", "IT", "eBanking")]
    public void OrganizationProjectPairsSplit(string input, string org, string project)
    {
        Assert.True(VariableGroupCommands.TrySplit(input, out var actualOrg, out var actualProject));
        Assert.Equal(org, actualOrg);
        Assert.Equal(project, actualProject);
    }

    [Theory]
    [InlineData("IT")]
    [InlineData("IT/")]
    [InlineData("/eBanking")]
    [InlineData("IT/eBanking/extra")]
    [InlineData("")]
    public void MalformedPairsAreRejected(string input)
        => Assert.False(VariableGroupCommands.TrySplit(input, out _, out _));
}

public class TuiFilterTests
{
    private static readonly List<VariableRow> Rows =
    [
        new("eBanking", "ApiWallet_Dev_AccsDevn", "aiTags", "EBanking.Dev.WebApi", false),
        new("ALM", "Alpha_Stage_Srv1", "AiEndPointAddress", "https://accstestn/", false),
        new("ALM", "Alpha_Stage_Srv1", "Password", "hunter2", true),
    ];

    [Fact]
    public void AnEmptyFilterKeepsEverything()
        => Assert.Equal(Rows.Count, TuiApp.Filter(Rows, string.Empty).Count);

    [Fact]
    public void FilterMatchesAnyVisibleColumnCaseInsensitively()
    {
        Assert.Single(TuiApp.Filter(Rows, "ebanking"), r => r.Project == "eBanking");
        Assert.Equal(2, TuiApp.Filter(Rows, "alpha_stage").Count);
        Assert.Equal(2, TuiApp.Filter(Rows, "AITAGS").Count + TuiApp.Filter(Rows, "accstestn").Count);
    }

    [Fact]
    public void FilteringNeverMatchesOnASecretValue()
    {
        // The secret is masked before it reaches the filter, so typing the real
        // value must not reveal which row holds it.
        Assert.Empty(TuiApp.Filter(Rows, "hunter2"));
        Assert.Single(TuiApp.Filter(Rows, "secret"));
    }

    /// <summary>
    /// A TUI where nothing can read it hangs forever. This is the same rule as
    /// the JSON default and exists for the same reason: piping must never block.
    /// <para>
    /// Regression: doctor --tui honoured the flag when piped and hung until it
    /// was killed. The rule now lives in Bind, once, rather than in every
    /// command that opens a screen.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_redirected_stdout_overrides_the_tui_flag(bool redirected, bool expected)
    {
        var root = new System.CommandLine.RootCommand();
        GlobalOptions.AddTo(root);

        var settings = GlobalOptions.Bind(
            root.Parse("--tui --devops http://s --collection c"), redirected);

        Assert.Equal(expected, settings.Tui);
    }
}
