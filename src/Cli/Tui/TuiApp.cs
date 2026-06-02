namespace Plumb.Cli.Tui;

using System.Collections.ObjectModel;

using Terminal.Gui;

/// <summary>
/// The interactive layer, on Terminal.Gui v2.
/// <para>
/// Spectre.Console gave the prior toolset rich one-shot output — tables, a live display,
/// a multi-select prompt — but no application model: no widget tree, no focus
/// management, no event loop, no resize handling. Terminal.Gui supplies those,
/// which is what makes a browsable filter-as-you-type screen possible at all.
/// </para>
/// <para>
/// These entry points take already-fetched rows and return plain data. No API
/// call happens in here, so every screen can be driven from a fixture.
/// </para>
/// </summary>
internal static class TuiApp
{
    /// <summary>Browsable results with a live filter. Esc exits.</summary>
    public static void RunSearch(IReadOnlyList<VariableRow> rows, string query)
    {
        Application.Init();
        try
        {
            var screen = new SearchScreen(rows, query);
            Application.Run(screen.Window);
            screen.Window.Dispose();
        }
        finally
        {
            Application.Shutdown();
        }
    }

    /// <summary>The probe matrix, with a detail pane for the selected row. Esc exits.</summary>
    public static void RunDoctor(
        IReadOnlyList<Plumb.AzureDevOps.Api.Versioning.ProbeResult> results, string server)
        => Run(() => new DoctorScreen(results, server).Window);

    /// <summary>One variable group's full contents. Esc goes back.</summary>
    public static void RunGroupDetail(string project, string group, IReadOnlyList<VariableRow> rows)
        => Run(() => new GroupDetailScreen(project, group, rows).Window);

    /// <summary>The tail of the log file. Esc goes back.</summary>
    public static void RunLog(string path)
        => Run(() => new LogScreen(path).Window);

    /// <summary>The home screen. Returns what the user picked.</summary>
    public static HomeChoice RunHome(string? server, string? collection, string logFile)
    {
        var choice = HomeChoice.Quit;

        Application.Init();
        try
        {
            var screen = new HomeScreen(server, collection, logFile);
            Application.Run(screen.Window);
            choice = screen.Selected;
            screen.Window.Dispose();
        }
        finally
        {
            Application.Shutdown();
        }

        return choice;
    }

    /// <summary>A one-field prompt. Returns null if cancelled.</summary>
    public static string? Ask(string title, string prompt)
    {
        string? answer = null;

        Application.Init();
        try
        {
            var input = new TextField { X = 1, Y = 2, Width = Dim.Fill(2) };
            var ok = new Button { X = 1, Y = 4, Text = "_OK", IsDefault = true };
            var cancel = new Button { X = Pos.Right(ok) + 2, Y = 4, Text = "_Cancel" };

            var dialog = new Window { Title = title, Width = Dim.Fill(), Height = Dim.Fill() };
            dialog.Add(new Label { X = 1, Y = 1, Text = prompt }, input, ok, cancel);

            ok.Accepting += (_, _) =>
            {
                answer = input.Text?.ToString();
                Application.RequestStop();
            };
            cancel.Accepting += (_, _) => Application.RequestStop();
            dialog.KeyDown += (_, key) =>
            {
                if (key == Key.Esc)
                {
                    Application.RequestStop();
                }
            };

            Application.Run(dialog);
            dialog.Dispose();
        }
        finally
        {
            Application.Shutdown();
        }

        return answer;
    }

    /// <summary>A message the user has to acknowledge.</summary>
    public static void Message(string title, string text)
    {
        Application.Init();
        try
        {
            MessageBox.Query(title, text, "_OK");
        }
        finally
        {
            Application.Shutdown();
        }
    }

    /// <summary>
    /// Init, run one window, shut down. Every entry point needs the same
    /// bracketing, and Terminal.Gui leaves the terminal unusable if Shutdown is
    /// skipped after a throw — hence the finally rather than a tidy call at the
    /// end.
    /// </summary>
    private static void Run(Func<Window> build)
    {
        Application.Init();
        try
        {
            var window = build();
            Application.Run(window);
            window.Dispose();
        }
        finally
        {
            Application.Shutdown();
        }
    }

    /// <summary>
    /// The replacement confirmation: the Terminal.Gui equivalent of the prior toolset's
    /// <c>MultiSelectionPrompt</c>. Returns the project-to-variable-group
    /// selection the replace service expects, or <see langword="null"/> if the
    /// user cancelled.
    /// </summary>
    public static Dictionary<string, List<string>>? ConfirmReplace(
        IReadOnlyList<VariableRow> rows,
        string newValue)
    {
        var targets = Targets(rows);
        if (targets.Count == 0)
        {
            return null;
        }

        Dictionary<string, List<string>>? result = null;

        Application.Init();
        try
        {
            var window = new Window
            {
                Title = $"plumb — replace with '{newValue}'   (Space toggles, Enter applies, Esc cancels)",
                Width = Dim.Fill(),
                Height = Dim.Fill(),
            };

            var prompt = new Label
            {
                X = 0,
                Y = 0,
                Text = $"{rows.Count} variable(s) in {targets.Count} group(s) would change:",
            };

            var list = new ListView
            {
                X = 0,
                Y = 1,
                Width = Dim.Fill(),
                Height = Dim.Fill(2),
                AllowsMarking = true,
            };
            list.SetSource(new ObservableCollection<string>(
                targets.Select(t => $"{t.Project}  /  {t.Group}").ToList()));

            // Default to everything marked: the user narrowed the set by running
            // the command, so opting a group out is the exception.
            for (var i = 0; i < targets.Count; i++)
            {
                list.Source.SetMark(i, true);
            }

            var apply = new Button { X = 0, Y = Pos.AnchorEnd(1), Text = "_Apply" };
            var cancel = new Button { X = Pos.Right(apply) + 2, Y = Pos.AnchorEnd(1), Text = "_Cancel" };

            void Accept()
            {
                result = Collect(targets, list.Source.IsMarked);
                Application.RequestStop();
            }

            apply.Accepting += (_, _) => Accept();
            cancel.Accepting += (_, _) =>
            {
                result = null;
                Application.RequestStop();
            };

            window.KeyDown += (_, key) =>
            {
                if (key == Key.Esc)
                {
                    result = null;
                    Application.RequestStop();
                    key.Handled = true;
                }
            };

            window.Add(prompt, list, apply, cancel);
            list.SetFocus();
            Application.Run(window);
            window.Dispose();
        }
        finally
        {
            Application.Shutdown();
        }

        return result;
    }

    /// <summary>The distinct project/variable-group pairs a replacement would touch.</summary>
    internal static List<(string Project, string Group)> Targets(IReadOnlyList<VariableRow> rows)
        => [.. rows
            .Select(r => (r.Project, r.Group))
            .Distinct()
            .OrderBy(t => t.Project, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Group, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Turns the marked rows into the selection shape
    /// <c>VariableReplaceService</c> expects. Split out from the view so the
    /// mapping can be tested without a terminal.
    /// </summary>
    internal static Dictionary<string, List<string>> Collect(
        IReadOnlyList<(string Project, string Group)> targets,
        Func<int, bool> isMarked)
    {
        var chosen = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        for (var i = 0; i < targets.Count; i++)
        {
            if (!isMarked(i))
            {
                continue;
            }

            var (project, group) = targets[i];
            if (!chosen.TryGetValue(project, out var groups))
            {
                groups = [];
                chosen[project] = groups;
            }

            groups.Add(group);
        }

        return chosen;
    }

    /// <summary>Case-insensitive substring match across every visible column.</summary>
    internal static List<VariableRow> Filter(IReadOnlyList<VariableRow> rows, string needle)
        => string.IsNullOrEmpty(needle)
            ? [.. rows]
            : [.. rows.Where(r =>
                r.Project.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || r.Group.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || r.Key.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || r.DisplayValue.Contains(needle, StringComparison.OrdinalIgnoreCase))];
}
