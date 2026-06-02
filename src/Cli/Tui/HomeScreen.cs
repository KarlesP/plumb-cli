namespace Plumb.Cli.Tui;

using System.Collections.ObjectModel;

using Terminal.Gui;

/// <summary>What the user picked on the home screen.</summary>
public enum HomeChoice
{
    Quit,
    Search,
    Doctor,
    Log,
}

/// <summary>
/// What bare <c>plumb</c> opens.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately not a dashboard. Nothing has been fetched yet, so the honest
/// thing to show is what the tool is pointed at and what can be done from here —
/// a screen that opened by running a probe against whatever server happened to
/// be configured would be a surprising thing for typing a bare command.
/// </para>
/// <para>
/// The configuration is shown because the commonest confusion is not knowing
/// which server is about to be contacted, and the environment variables make
/// that invisible on the command line.
/// </para>
/// </remarks>
internal sealed class HomeScreen
{
    private static readonly (HomeChoice Choice, string Label)[] Entries =
    [
        (HomeChoice.Search, "Search variables"),
        (HomeChoice.Doctor, "Doctor — what api-versions does this server support?"),
        (HomeChoice.Log, "View the log"),
        (HomeChoice.Quit, "Quit"),
    ];

    public HomeScreen(string? server, string? collection, string logFile)
    {
        Window = new Window
        {
            Title = "plumb   (Enter selects, Esc quits)",
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(),
        };

        var configured = !string.IsNullOrWhiteSpace(server);

        Configuration = new Label
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = 3,
            Text = ConfigurationText(server, collection, logFile),
        };

        Menu = new ListView
        {
            X = 0,
            Y = 4,
            Width = Dim.Fill(),
            Height = Dim.Fill(1),
        };
        Menu.SetSource(new ObservableCollection<string>(
            Entries.Select(e => "  " + e.Label).ToList()));

        Hint = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Text = configured
                ? string.Empty
                : "No server configured. Set $PLUMB_DEVOPS and $PLUMB_COLLECTION, or pass --devops.",
        };

        Menu.OpenSelectedItem += (_, _) => Choose(Entries[Menu.SelectedItem].Choice);

        Window.KeyDown += (_, key) =>
        {
            if (key == Key.Esc)
            {
                Choose(HomeChoice.Quit);
            }
        };

        Window.Add(Configuration, Menu, Hint);
    }

    public Window Window { get; }

    public Label Configuration { get; }

    public ListView Menu { get; }

    public Label Hint { get; }

    /// <summary>What the user picked, once the screen has stopped.</summary>
    public HomeChoice Selected { get; private set; } = HomeChoice.Quit;

    internal static string ConfigurationText(string? server, string? collection, string logFile) =>
        $"""
        Server:     {(string.IsNullOrWhiteSpace(server) ? "(not set)" : server)}
        Collection: {(string.IsNullOrWhiteSpace(collection) ? "(not set)" : collection)}
        Log:        {logFile}
        """;

    /// <summary>Records the choice and stops the screen. Exposed for tests.</summary>
    internal void Choose(HomeChoice choice)
    {
        Selected = choice;
        Application.RequestStop();
    }
}
