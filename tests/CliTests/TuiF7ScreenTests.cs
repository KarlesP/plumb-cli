namespace Plumb.Cli.Tests;

using System;
using System.IO;
using System.Linq;

using Plumb.AzureDevOps.Api.Versioning;
using Plumb.Cli;
using Plumb.Cli.Tui;

using Terminal.Gui;

using Xunit;

/// <summary>
/// The screens added by F7, driven against <c>FakeDriver</c>: the real view tree
/// and the real wiring, with no terminal and nothing blocking.
/// </summary>
/// <remarks>
/// Terminal.Gui's <c>Application</c> is process-global static state, so these
/// share the existing collection and never run beside each other.
/// </remarks>
[Collection(nameof(TerminalGuiCollection))]
public class DoctorScreenTests
{
    private static readonly ProbeResult[] Results =
    [
        new("projects.list", ProbeStatus.Ok, "7.1",
            new ResourceDescriptor { MinVersion = "1.0", ReleasedVersion = "7.1", MaxVersion = "7.2" }, null),
        new("variablegroups.update", ProbeStatus.SchemaDrift, "7.1", null, "body does not fit VariableGroup"),
        new("tokens.pats", ProbeStatus.NotReleased, null,
            new ResourceDescriptor { MinVersion = "0.0", ReleasedVersion = "0.0", MaxVersion = "7.2" }, "advertised"),
        new("git.tags.get", ProbeStatus.Skipped, null, null, "needs an identifier the probe cannot invent"),
    ];

    [Fact]
    public void Builds_a_row_per_endpoint()
    {
        Application.Init(new FakeDriver());
        try
        {
            var screen = new DoctorScreen(Results, "http://server");
            Assert.Equal(Results.Length, screen.Table.Table.Rows);
        }
        finally
        {
            Application.Shutdown();
        }
    }

    /// <summary>The detail pane is the reason for a split view rather than a table alone.</summary>
    [Fact]
    public void Shows_detail_for_the_selected_row()
    {
        Application.Init(new FakeDriver());
        try
        {
            var screen = new DoctorScreen(Results, "http://server");
            Assert.Contains("projects.list", screen.DetailText);
        }
        finally
        {
            Application.Shutdown();
        }
    }

    /// <summary>
    /// Drift is counted separately from other failures. It is the finding the
    /// probe exists for, and it disappears inside a count of "problems".
    /// </summary>
    [Fact]
    public void Summary_names_drift_separately()
    {
        var summary = DoctorScreen.Summarise(Results);

        Assert.Contains("1 ok", summary);
        Assert.Contains("SCHEMA DRIFT", summary);
        Assert.Contains("skipped", summary);
    }

    [Fact]
    public void Drift_detail_says_what_to_do_about_it()
    {
        var text = DoctorScreen.Describe(Results[1]);

        Assert.Contains("SCHEMA DRIFT", text);
        Assert.Contains("Pin the endpoint", text);
    }

    /// <summary>401 is ambiguous on Azure DevOps, so the detail must not pick a side.</summary>
    [Fact]
    public void Denied_detail_names_both_causes()
    {
        var text = DoctorScreen.Describe(
            new ProbeResult("x", ProbeStatus.Unauthorized, null, null, "401"));

        Assert.Contains("credentials", text);
        Assert.Contains("scope", text);
    }
}

[Collection(nameof(TerminalGuiCollection))]
public class GroupDetailScreenTests
{
    private static readonly VariableRow[] Rows =
    [
        new("Payments", "Payments_DEV_web01", "AiTags", "enabled", false),
        new("Payments", "Payments_DEV_web01", "ApiKey", "hunter2", true),
    ];

    [Fact]
    public void Shows_every_variable_in_the_group()
    {
        Application.Init(new FakeDriver());
        try
        {
            var screen = new GroupDetailScreen("Payments", "Payments_DEV_web01", Rows);
            Assert.Equal(2, screen.Table.Table.Rows);
        }
        finally
        {
            Application.Shutdown();
        }
    }

    /// <summary>
    /// A screen that shows a secret because it is "only the detail view" is the
    /// same leak as printing one.
    /// </summary>
    [Fact]
    public void Never_renders_a_secret_value()
    {
        var table = GroupDetailScreen.BuildTable(Rows);
        var cells = table.Rows.Cast<System.Data.DataRow>()
            .SelectMany(r => r.ItemArray.Select(c => c?.ToString() ?? string.Empty));

        Assert.DoesNotContain("hunter2", cells);
        Assert.Contains(VariableRow.SecretPlaceholder, cells);
    }

    [Fact]
    public void Says_how_many_are_masked()
        => Assert.Contains("1 secret", GroupDetailScreen.StatusText(Rows));
}

public class LogScreenTests : IDisposable
{
    private readonly string path = Path.Combine(
        Path.GetTempPath(), $"plumb-log-{Guid.NewGuid():n}.log");

    [Fact]
    public void A_missing_log_says_so_rather_than_failing()
    {
        var (text, status) = LogScreen.Read(this.path, 100);

        Assert.Empty(text);
        Assert.Contains("no log", status);
    }

    [Fact]
    public void Shows_the_tail_and_says_it_is_a_tail()
    {
        File.WriteAllLines(this.path, Enumerable.Range(1, 50).Select(i => $"line {i}"));

        var (text, status) = LogScreen.Read(this.path, 10);

        Assert.Contains("line 50", text);
        Assert.DoesNotContain("line 40\n", text);
        Assert.Contains("last 10 of 50", status);
    }

    /// <summary>
    /// Serilog holds the log open while the process runs, and the live file is
    /// the only one anyone wants to look at.
    /// </summary>
    [Fact]
    public void Reads_a_file_that_is_still_open_for_writing()
    {
        using var writer = new StreamWriter(
            new FileStream(this.path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        {
            AutoFlush = true,
        };
        writer.WriteLine("while held open");

        var (text, _) = LogScreen.Read(this.path, 100);
        Assert.Contains("while held open", text);
    }

    public void Dispose()
    {
        if (File.Exists(this.path))
        {
            File.Delete(this.path);
        }
    }
}

[Collection(nameof(TerminalGuiCollection))]
public class HomeScreenTests
{
    [Fact]
    public void Shows_what_the_tool_is_pointed_at()
    {
        var text = HomeScreen.ConfigurationText("http://server", "DefaultCollection", "plumb.log");

        Assert.Contains("http://server", text);
        Assert.Contains("DefaultCollection", text);
        Assert.Contains("plumb.log", text);
    }

    /// <summary>
    /// The environment variables make the target invisible on the command line,
    /// so an unset server has to be said rather than discovered at the first 401.
    /// </summary>
    [Fact]
    public void Says_when_no_server_is_configured()
        => Assert.Contains("(not set)", HomeScreen.ConfigurationText(null, null, "plumb.log"));

    [Fact]
    public void Defaults_to_quitting()
    {
        Application.Init(new FakeDriver());
        try
        {
            var screen = new HomeScreen("http://server", "c", "plumb.log");
            Assert.Equal(HomeChoice.Quit, screen.Selected);
            Assert.Equal(4, screen.Menu.Source.Count);
        }
        finally
        {
            Application.Shutdown();
        }
    }
}
