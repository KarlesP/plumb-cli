// plumb — Azure DevOps Server toolset. Recreation of the prior toolset with Spectre.Console
// replaced by System.CommandLine for parsing and Terminal.Gui v2 for the TUI.
using System.CommandLine;

using Plumb.AzureDevOps.Api;
using Plumb.Cli;
using Plumb.Cli.Commands;

using Refit;

var root = new RootCommand("plumb inspects and edits Azure DevOps Server variable groups, headless or as a TUI.");
GlobalOptions.AddTo(root);
root.Add(VariableCommands.Build());
root.Add(VariableGroupCommands.Build());
root.Add(DoctorCommand.Build());
root.Add(RepoCommands.Build());

// Bare `plumb` opens the TUI, per the command contract. Piped, it prints help
// instead: a TUI where nothing can read it would hang, and a bare invocation is
// exactly what a script writes when it means "show me the usage".
root.SetAction(parse =>
{
    if (Console.IsOutputRedirected || Console.IsInputRedirected)
    {
        root.Parse("--help").Invoke();
        return 0;
    }

    return Home.Run(parse, root);
});

// A CLI that answers a wrong password with a .NET stack trace is unusable, and
// auth failures are the ordinary case, not the exceptional one. Everything below
// turns a thrown exception into one line on stderr and a non-zero exit code.
// EnableDefaultExceptionHandler must be off, or System.CommandLine swallows the
// exception first and prints the raw .NET stack trace itself — the catch blocks
// below never run.
var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };

try
{
    return await root.Parse(args).InvokeAsync(invocation);
}
catch (PlumbException ex)
{
    // One catch for every expected, user-facing error. See PlumbException.
    await Console.Error.WriteLineAsync($"plumb: {ex.Message}");
    return 1;
}
catch (ApiException ex)
{
    await Console.Error.WriteLineAsync(ErrorReport.Format(ex));
    return 1;
}
catch (HttpRequestException ex)
{
    await Console.Error.WriteLineAsync($"plumb: cannot reach the server: {ex.Message}");
    return 1;
}

