namespace Plumb.Cli.Tui;

using System.Data;

using Plumb.AzureDevOps.Api.Versioning;

using Terminal.Gui;

/// <summary>
/// The probe matrix: endpoints down, what the server said across, and the detail
/// of whichever row is selected.
/// </summary>
/// <remarks>
/// <para>
/// This is the screen the TUI-library choice was going to be judged on. A grid
/// rebuilt wholesale from a probe result is what an immediate-mode toolkit like
/// ratatui handles most naturally, and a retained widget tree handles worst,
/// because the table has to be told what changed rather than simply redrawn.
/// </para>
/// <para>
/// It turns out fine here for one reason: the probe result never changes while
/// the screen is open. The table is built once from an immutable list and only
/// the detail pane reacts to selection, so there is no synchronisation problem
/// to get wrong. A live-updating probe would be a different story, and that is
/// the point at which <c>docs/TUI-LIBRARIES.md</c> says to revisit.
/// </para>
/// <para>
/// Construction is separate from <c>Application.Run</c> so the view tree can be
/// exercised against <c>FakeDriver</c>, with no terminal and nothing blocking.
/// </para>
/// </remarks>
internal sealed class DoctorScreen
{
    private readonly IReadOnlyList<ProbeResult> results;

    public DoctorScreen(IReadOnlyList<ProbeResult> results, string server)
    {
        this.results = results;

        Window = new Window
        {
            Title = $"plumb — doctor: {server}   (Esc quits)",
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(),
        };

        Table = new TableView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Percent(60),
            FullRowSelect = true,
            Table = new DataTableSource(BuildTable(results)),
        };

        Detail = new TextView
        {
            X = 0,
            Y = Pos.Bottom(Table),
            Width = Dim.Fill(),
            Height = Dim.Fill(1),
            ReadOnly = true,
            WordWrap = true,
        };

        Status = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Text = Summarise(results),
        };

        Table.SelectedCellChanged += (_, _) => ShowSelected();

        Window.Add(Table, Detail, Status);
        ShowSelected();
    }

    public Window Window { get; }

    public TableView Table { get; }

    /// <summary>Why the selected endpoint got the verdict it did.</summary>
    public TextView Detail { get; }

    public Label Status { get; }

    /// <summary>The detail text for the selected row. Exposed for tests.</summary>
    public string DetailText => Detail.Text?.ToString() ?? string.Empty;

    /// <summary>
    /// A one-line summary. Drift is named separately from other failures because
    /// it is the finding the whole feature exists for, and it is easy to lose in
    /// a count of "problems".
    /// </summary>
    internal static string Summarise(IReadOnlyList<ProbeResult> results)
    {
        var ok = results.Count(r => r.Status == ProbeStatus.Ok);
        var drift = results.Count(r => r.Status == ProbeStatus.SchemaDrift);
        var skipped = results.Count(r => r.Status == ProbeStatus.Skipped);
        var other = results.Count - ok - drift - skipped;

        var summary = $"{ok} ok";
        if (drift > 0)
        {
            summary += $"   {drift} SCHEMA DRIFT";
        }

        if (other > 0)
        {
            summary += $"   {other} unusable";
        }

        if (skipped > 0)
        {
            summary += $"   {skipped} skipped";
        }

        return summary;
    }

    internal static DataTable BuildTable(IReadOnlyList<ProbeResult> results)
    {
        var table = new DataTable();
        table.Columns.Add("Endpoint");
        table.Columns.Add("Status");
        table.Columns.Add("Using");
        table.Columns.Add("Server min");
        table.Columns.Add("Server released");

        foreach (var r in results)
        {
            table.Rows.Add(
                r.EndpointId,
                r.Glyph,
                r.Selected ?? "-",
                r.Server?.MinVersion ?? "-",
                r.Server?.ReleasedVersion ?? "-");
        }

        return table;
    }

    /// <summary>The detail for one result, as shown in the lower pane.</summary>
    internal static string Describe(ProbeResult result) => result.Status switch
    {
        ProbeStatus.Ok =>
            $"{result.EndpointId}\n\nCalls will use api-version {result.Selected}."
            + (result.Server is null
                ? string.Empty
                : $"\nThe server supports {result.Server.MinVersion} to {result.Server.ReleasedVersion}"
                  + $" (advertised maximum {result.Server.MaxVersion})."),

        ProbeStatus.SchemaDrift =>
            $"{result.EndpointId}\n\nSCHEMA DRIFT at {result.Selected}.\n\n"
            + "The server accepts this version and returns a body that no longer fits our model.\n"
            + "Pin the endpoint to a version that works, or update the model.\n\n"
            + (result.Detail ?? string.Empty),

        ProbeStatus.NotReleased =>
            $"{result.EndpointId}\n\nAdvertised but not released.\n\n"
            + "The server lists this resource with releasedVersion 0.0, which means every call to it\n"
            + "fails regardless of credentials. It is never negotiated to.\n\n"
            + (result.Detail ?? string.Empty),

        ProbeStatus.Skipped =>
            $"{result.EndpointId}\n\nNot probed.\n\n{result.Detail}",

        ProbeStatus.Unauthorized =>
            $"{result.EndpointId}\n\nDenied.\n\n"
            + "Azure DevOps returns 401 both for wrong credentials and for a valid token missing a\n"
            + "scope, so this does not distinguish them on its own.\n\n"
            + (result.Detail ?? string.Empty),

        _ => $"{result.EndpointId}\n\n{result.Status}.\n\n{result.Detail}",
    };

    private void ShowSelected()
    {
        var index = Table.SelectedRow;
        if (index < 0 || index >= results.Count)
        {
            return;
        }

        Detail.Text = Describe(results[index]);
    }
}
