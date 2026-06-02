namespace Plumb.Cli.Tui;

using System.Text;

using Terminal.Gui;

/// <summary>
/// The log pane: the tail of the file the tracing sink is writing.
/// </summary>
/// <remarks>
/// <para>
/// Reads the file rather than subscribing to the logger. The Serilog file sink
/// is already the single place log output goes — deliberately, because writing
/// to stdout or stderr while Terminal.Gui owns the alternate screen corrupts it.
/// Adding a second in-memory sink to feed this pane would mean two sources of
/// truth that can disagree.
/// </para>
/// <para>
/// Opened with sharing, because Serilog holds the file open while the process
/// runs. Reading it without <see cref="FileShare.ReadWrite"/> throws on the
/// file the tool is writing to right now, which is the only file anyone wants to
/// look at.
/// </para>
/// </remarks>
internal sealed class LogScreen
{
    private const int DefaultTail = 500;

    public LogScreen(string path, int tail = DefaultTail)
    {
        Path = path;

        Window = new Window
        {
            Title = $"plumb — log: {path}   (r reloads, Esc goes back)",
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(),
        };

        View = new TextView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(1),
            ReadOnly = true,
        };

        Status = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
        };

        Tail = tail;
        Reload();

        Window.KeyDown += (_, key) =>
        {
            if (key == Key.R)
            {
                Reload();
            }
        };

        Window.Add(View, Status);
    }

    public Window Window { get; }

    public TextView View { get; }

    public Label Status { get; }

    public string Path { get; }

    public int Tail { get; }

    /// <summary>Re-reads the file. Bound to <c>r</c>.</summary>
    public void Reload()
    {
        var (text, status) = Read(Path, Tail);
        View.Text = text;
        Status.Text = status;
    }

    /// <summary>
    /// The last <paramref name="tail"/> lines, and a line describing what was
    /// read. Pure, so the file handling can be tested without a view.
    /// </summary>
    internal static (string Text, string Status) Read(string path, int tail)
    {
        if (!File.Exists(path))
        {
            return (string.Empty, $"no log at {path} yet — run a command with -v d");
        }

        try
        {
            // FileShare.ReadWrite: Serilog holds this open while we are running,
            // and the live file is the only one worth looking at.
            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var lines = new Queue<string>(tail);
            var total = 0;

            while (reader.ReadLine() is { } line)
            {
                total++;
                lines.Enqueue(line);
                if (lines.Count > tail)
                {
                    lines.Dequeue();
                }
            }

            var shown = lines.Count;
            var status = shown < total
                ? $"showing the last {shown} of {total} lines"
                : $"{total} line(s)";

            return (string.Join('\n', lines), status);
        }
        catch (IOException e)
        {
            return (string.Empty, $"could not read {path}: {e.Message}");
        }
    }
}
