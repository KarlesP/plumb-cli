namespace Plumb.Cli.Tui;

using System.Data;

using Terminal.Gui;

/// <summary>
/// The search/browse screen: a live filter over an already-fetched result set.
/// <para>
/// Construction is deliberately separate from <see cref="Application.Run(Toplevel, Func{Exception, bool})"/>
/// so the view tree and the filter wiring can be exercised in tests against
/// <c>FakeDriver</c>, with no terminal and nothing blocking.
/// </para>
/// </summary>
internal sealed class SearchScreen
{
    private readonly IReadOnlyList<VariableRow> allRows;

    public SearchScreen(IReadOnlyList<VariableRow> rows, string query)
    {
        allRows = rows;

        Window = new Window
        {
            Title = $"plumb — variable search: {query}   (Esc quits)",
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(),
        };

        var filterLabel = new Label { X = 0, Y = 0, Text = "Filter: " };

        Filter = new TextField
        {
            X = Pos.Right(filterLabel),
            Y = 0,
            Width = Dim.Fill(),
        };

        Table = new TableView
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = Dim.Fill(1),
            FullRowSelect = true,
            Table = new DataTableSource(BuildTable(rows)),
        };

        Status = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Text = StatusText(rows.Count, rows.Count),
        };

        Filter.TextChanged += (_, _) => Apply(Filter.Text?.ToString() ?? string.Empty);

        Window.KeyDown += (_, key) =>
        {
            if (key == Key.Esc)
            {
                Application.RequestStop();
                key.Handled = true;
            }
        };

        Window.Add(filterLabel, Filter, Table, Status);
    }

    public Window Window { get; }

    public TextField Filter { get; }

    public TableView Table { get; }

    public Label Status { get; }

    /// <summary>Rows currently displayed. Exposed for tests.</summary>
    public int VisibleRowCount => Table.Table?.Rows ?? 0;

    /// <summary>Re-filters the table. Called by the filter field's change event.</summary>
    public void Apply(string needle)
    {
        var filtered = TuiApp.Filter(allRows, needle);
        Table.Table = new DataTableSource(BuildTable(filtered));
        Status.Text = StatusText(filtered.Count, allRows.Count);
        Table.SetNeedsDraw();
    }

    private static string StatusText(int shown, int total)
        => shown == total ? $" {total} variable(s)" : $" {shown} of {total} variable(s)";

    private static DataTable BuildTable(IReadOnlyList<VariableRow> rows)
    {
        var table = new DataTable();
        table.Columns.Add("Project");
        table.Columns.Add("Variable Group");
        table.Columns.Add("Key");
        table.Columns.Add("Value");

        foreach (var row in rows)
        {
            table.Rows.Add(row.Project, row.Group, row.Key, row.DisplayValue);
        }

        return table;
    }
}
