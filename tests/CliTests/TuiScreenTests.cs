namespace Plumb.Cli.Tests;

using Plumb.Cli;
using Plumb.Cli.Tui;

using Terminal.Gui;

using Xunit;

/// <summary>
/// Drives the real Terminal.Gui view tree against <c>FakeDriver</c>: no terminal,
/// nothing blocking, but the actual widgets and the actual event wiring.
/// <para>
/// Terminal.Gui's <c>Application</c> is process-global static state, so these
/// tests must not run beside each other.
/// </para>
/// </summary>
[Collection(nameof(TerminalGuiCollection))]
public class SearchScreenTests
{
    private static readonly List<VariableRow> Rows =
    [
        new("eBanking", "ApiWallet_Dev_AccsDevn", "aiTags", "EBanking.Dev.WebApi", false),
        new("ALM", "Alpha_Stage_Srv1", "AiEndPointAddress", "https://accstestn/", false),
        new("ALM", "Alpha_Stage_Srv1", "Password", "hunter2", true),
    ];

    [Fact]
    public void TheScreenBuildsWithEveryRowVisible()
    {
        using var _ = new TerminalGuiFixture();

        var screen = new SearchScreen(Rows, "aiTags");

        Assert.Equal(Rows.Count, screen.VisibleRowCount);
        Assert.Contains("aiTags", screen.Window.Title.ToString(), StringComparison.Ordinal);
        Assert.Contains("3 variable(s)", screen.Status.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TypingInTheFilterFieldNarrowsTheTable()
    {
        using var _ = new TerminalGuiFixture();

        var screen = new SearchScreen(Rows, "aiTags");

        // Assigning Text raises TextChanged, which is the wiring under test:
        // the table must react without anyone calling Apply directly.
        screen.Filter.Text = "ALM";

        Assert.Equal(2, screen.VisibleRowCount);
        Assert.Contains("2 of 3", screen.Status.Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ClearingTheFilterRestoresEveryRow()
    {
        using var _ = new TerminalGuiFixture();

        var screen = new SearchScreen(Rows, "aiTags");
        screen.Filter.Text = "ALM";
        screen.Filter.Text = string.Empty;

        Assert.Equal(Rows.Count, screen.VisibleRowCount);
    }

    [Fact]
    public void ASecretValueIsNotBrowsableThroughTheFilter()
    {
        using var _ = new TerminalGuiFixture();

        var screen = new SearchScreen(Rows, "aiTags");
        screen.Filter.Text = "hunter2";

        Assert.Equal(0, screen.VisibleRowCount);
    }
}

public class ReplaceSelectionTests
{
    private static readonly List<VariableRow> Rows =
    [
        new("ALM", "Alpha_Stage_Srv1", "aiTags", "one", false),
        new("ALM", "Alpha_Stage_Srv1", "other", "two", false),
        new("ALM", "Alpha_Dev_Srv1", "aiTags", "three", false),
        new("eBanking", "Wallet_Dev_Srv2", "aiTags", "four", false),
    ];

    [Fact]
    public void TargetsAreTheDistinctProjectAndGroupPairs()
    {
        var targets = TuiApp.Targets(Rows);

        Assert.Equal(3, targets.Count);
        Assert.Equal(("ALM", "Alpha_Dev_Srv1"), targets[0]);
        Assert.Equal(("ALM", "Alpha_Stage_Srv1"), targets[1]);
        Assert.Equal(("eBanking", "Wallet_Dev_Srv2"), targets[2]);
    }

    [Fact]
    public void MarkedGroupsAreCollectedPerProject()
    {
        var targets = TuiApp.Targets(Rows);
        var selection = TuiApp.Collect(targets, _ => true);

        Assert.Equal(2, selection["ALM"].Count);
        Assert.Single(selection["eBanking"]);
    }

    [Fact]
    public void UnmarkingAGroupDropsItAndDropsAnEmptiedProject()
    {
        var targets = TuiApp.Targets(Rows);

        // Keep only ALM/Alpha_Stage_Srv1.
        var selection = TuiApp.Collect(targets, i => i == 1);

        Assert.Single(selection);
        Assert.Equal(["Alpha_Stage_Srv1"], selection["ALM"]);
        Assert.False(selection.ContainsKey("eBanking"));
    }

    [Fact]
    public void NothingMarkedYieldsNoSelection()
        => Assert.Empty(TuiApp.Collect(TuiApp.Targets(Rows), _ => false));
}

/// <summary>Initialises Terminal.Gui on the headless driver and tears it down.</summary>
internal sealed class TerminalGuiFixture : IDisposable
{
    public TerminalGuiFixture() => Application.Init(new FakeDriver());

    public void Dispose() => Application.Shutdown();
}

[CollectionDefinition(nameof(TerminalGuiCollection), DisableParallelization = true)]
public class TerminalGuiCollection;
