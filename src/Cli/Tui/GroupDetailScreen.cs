namespace Plumb.Cli.Tui;

using System.Data;

using Terminal.Gui;

/// <summary>
/// One variable group's contents: every variable in it, not only the ones that
/// matched a search.
/// </summary>
/// <remarks>
/// The search screen answers "where does this value appear". This answers "what
/// else is in that group", which is the question people actually ask next before
/// changing anything.
/// </remarks>
internal sealed class GroupDetailScreen
{
    public GroupDetailScreen(string project, string group, IReadOnlyList<VariableRow> rows)
    {
        Rows = rows;

        Window = new Window
        {
            Title = $"plumb — {project} / {group}   (Esc goes back)",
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
            Height = Dim.Fill(1),
            FullRowSelect = true,
            Table = new DataTableSource(BuildTable(rows)),
        };

        Status = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Text = StatusText(rows),
        };

        Window.Add(Table, Status);
    }

    public Window Window { get; }

    public TableView Table { get; }

    public Label Status { get; }

    public IReadOnlyList<VariableRow> Rows { get; }

    internal static DataTable BuildTable(IReadOnlyList<VariableRow> rows)
    {
        var table = new DataTable();
        table.Columns.Add("Key");
        table.Columns.Add("Value");
        table.Columns.Add("Secret");

        foreach (var row in rows)
        {
            // DisplayValue, never Value. A screen that shows a secret because it
            // is "only the detail view" is the same leak as printing one.
            table.Rows.Add(row.Key, row.DisplayValue, row.IsSecret ? "yes" : string.Empty);
        }

        return table;
    }

    internal static string StatusText(IReadOnlyList<VariableRow> rows)
    {
        var secrets = rows.Count(r => r.IsSecret);
        var text = $"{rows.Count} variable(s)";
        return secrets > 0 ? $"{text}, {secrets} secret and masked" : text;
    }
}
