namespace Plumb.Cli;

using System.CommandLine;

using Plumb.Cli.Tui;

/// <summary>
/// What bare <c>plumb</c> does: show where the tool is pointed, and hand off to
/// whichever command the user picks.
/// </summary>
/// <remarks>
/// Re-enters the ordinary command line rather than calling the commands
/// directly, so a screen reached from here behaves exactly as it does when typed
/// — including the settings resolution and the error handling. A second code
/// path into the same features is how the two drift apart.
/// </remarks>
internal static class Home
{
    public static int Run(ParseResult parse, RootCommand root)
    {
        var settings = GlobalOptions.Bind(parse, stdoutIsRedirected: false, requiresServer: false);

        while (true)
        {
            var choice = TuiApp.RunHome(settings.DevOps, settings.Collection, settings.LogFile);

            switch (choice)
            {
                case HomeChoice.Quit:
                    return 0;

                case HomeChoice.Log:
                    TuiApp.RunLog(settings.LogFile);
                    break;

                case HomeChoice.Doctor:
                    if (Missing(settings)) { break; }
                    root.Parse("doctor --tui").Invoke();
                    break;

                case HomeChoice.Search:
                    if (Missing(settings)) { break; }
                    var query = TuiApp.Ask("Search", "Text to search for:");
                    if (!string.IsNullOrWhiteSpace(query))
                    {
                        root.Parse($"variable search {query} --tui").Invoke();
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Anything that contacts a server needs one. Said here rather than letting
    /// the command fail, because a TUI that flashes an error and returns to a
    /// menu tells the user nothing.
    /// </summary>
    private static bool Missing(GlobalSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.DevOps) && !string.IsNullOrWhiteSpace(settings.Collection))
        {
            return false;
        }

        TuiApp.Message(
            "No server configured",
            "Set $PLUMB_DEVOPS and $PLUMB_COLLECTION, or pass --devops and --collection.");
        return true;
    }
}
