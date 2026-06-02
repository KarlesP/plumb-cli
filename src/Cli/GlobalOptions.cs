namespace Plumb.Cli;

using System.CommandLine;

using Plumb.AzureDevOps.Api;
using Plumb.AzureDevOps.Api.Authentication;

using Serilog.Events;

/// <summary>
/// The options every command accepts. These are the System.CommandLine
/// equivalent of the prior toolset's <c>AlphaCliSettings</c> deriving from
/// <c>LogCommandSettings</c>: marking an option <see cref="Option.Recursive"/>
/// makes it available to every subcommand without redeclaring it.
/// </summary>
internal static class GlobalOptions
{
    public static readonly Option<string> DevOps =
        new("--devops")
        {
            Description = "URL of the Azure DevOps server. Or set $PLUMB_DEVOPS.",
            Recursive = true,
        };

    public static readonly Option<string> Collection =
        new("--collection")
        {
            Description = "Collection or organisation to operate on. Or set $PLUMB_COLLECTION.",
            Recursive = true,
        };

    public static readonly Option<string> LogFile =
        new("--log-file")
        {
            Description = "Path and file name for logging.",
            DefaultValueFactory = _ => "plumb.log",
            Recursive = true,
        };

    public static readonly Option<string> Verbosity =
        new("--verbosity", "-v")
        {
            Description = "Minimum level for logging: d, v, i, w, e or f.",
            DefaultValueFactory = _ => "w",
            Recursive = true,
        };

    public static readonly Option<string> Format =
        new("--format")
        {
            Description = "Output format: table, json or csv.",
            DefaultValueFactory = _ => "table",
            Recursive = true,
        };

    public static readonly Option<bool> Yes =
        new("--yes", "--unattended")
        {
            Description = "Skip confirmation prompts.",
            Recursive = true,
        };

    public static readonly Option<string> Auth =
        new("--auth")
        {
            Description = "Authentication mode: auto, pat, integrated or ntlm.",
            DefaultValueFactory = _ => "auto",
            Recursive = true,
        };

    public static readonly Option<string?> Pat =
        new("--pat")
        {
            Description = "Personal access token. Prefer $PLUMB_PAT: a token in a flag lands in shell history.",
            Recursive = true,
        };

    public static readonly Option<string?> User =
        new("--user")
        {
            Description = @"User name for NTLM, as DOMAIN\USER.",
            Recursive = true,
        };

    public static readonly Option<string?> Password =
        new("--password")
        {
            Description = "Password for --user. Prefer $PLUMB_PASSWORD.",
            Recursive = true,
        };

    public static readonly Option<string?> ApiVersion =
        new("--api-version")
        {
            Description = "Force one api-version for every call, overriding the manifest.",
            Recursive = true,
        };

    public static readonly Option<bool> ShowApiVersion =
        new("--show-api-version")
        {
            Description = "Print the api-version used for each endpoint to stderr.",
            Recursive = true,
        };

    public static readonly Option<bool> Tui =
        new("--tui")
        {
            Description = "Open the TUI seeded with these arguments.",
            Recursive = true,
        };

    static GlobalOptions()
    {
        Verbosity.AcceptOnlyFromAmong("d", "v", "i", "w", "e", "f");
        Format.AcceptOnlyFromAmong("table", "json", "csv");
        Auth.AcceptOnlyFromAmong("auto", "pat", "integrated", "ntlm");
    }

    public static void AddTo(Command command)
    {
        command.Add(DevOps);
        command.Add(Collection);
        command.Add(LogFile);
        command.Add(Verbosity);
        command.Add(Format);
        command.Add(Yes);
        command.Add(ApiVersion);
        command.Add(ShowApiVersion);
        command.Add(Auth);
        command.Add(Pat);
        command.Add(User);
        command.Add(Password);
        command.Add(Tui);
    }

    /// <summary>
    /// Reads the global options out of a parse result. <paramref name="stdoutIsRedirected"/>
    /// is passed in rather than read here so the rule can be unit tested.
    /// </summary>
    /// <param name="requiresServer">
    /// Whether this command talks to a server. <c>repo init</c> writes files and
    /// contacts nothing, so demanding --devops from it would be asking for a
    /// value that is never used.
    /// </param>
    public static GlobalSettings Bind(
        ParseResult parse, bool stdoutIsRedirected, bool requiresServer = true)
    {
        var requested = parse.GetValue(Format) ?? "table";
        var explicitFormat = parse.GetResult(Format) is { Implicit: false };

        return new GlobalSettings(
            DevOps: requiresServer
                ? Require(parse.GetValue(DevOps), "PLUMB_DEVOPS", "--devops")
                : Fallback(parse.GetValue(DevOps), "PLUMB_DEVOPS") ?? string.Empty,
            Collection: requiresServer
                ? Require(parse.GetValue(Collection), "PLUMB_COLLECTION", "--collection")
                : Fallback(parse.GetValue(Collection), "PLUMB_COLLECTION") ?? string.Empty,
            LogFile: parse.GetValue(LogFile) ?? "plumb.log",
            LogLevel: ParseVerbosity(parse.GetValue(Verbosity) ?? "w"),
            Format: ResolveFormat(requested, explicitFormat, !stdoutIsRedirected),
            Yes: parse.GetValue(Yes),
            ApiVersion: parse.GetValue(ApiVersion),
            ShowApiVersion: parse.GetValue(ShowApiVersion),
            Auth: ParseAuth(parse.GetValue(Auth) ?? "auto"),
            Pat: Fallback(parse.GetValue(Pat), "PLUMB_PAT"),
            User: Fallback(parse.GetValue(User), "PLUMB_USER"),
            Password: Fallback(parse.GetValue(Password), "PLUMB_PASSWORD"),
            // A TUI where nothing can read it hangs forever, so a redirected
            // stdout overrides --tui rather than arguing with it. Same rule as
            // the format default below, and for the same reason: piping must
            // never block. Applied here, once, because every command that opens
            // a screen would otherwise have to remember it — and doctor --tui
            // did not.
            Tui: parse.GetValue(Tui) && !stdoutIsRedirected);
    }

    /// <summary>Flag first, then environment variable, then null. For optional settings.</summary>
    internal static string? Fallback(string? flagValue, string environmentVariable)
        => !string.IsNullOrWhiteSpace(flagValue)
            ? flagValue
            : Environment.GetEnvironmentVariable(environmentVariable) is { } v && !string.IsNullOrWhiteSpace(v)
                ? v
                : null;

    /// <summary>Maps the --auth letter values onto the enum.</summary>
    internal static AuthMode ParseAuth(string value) => value switch
    {
        "auto" => AuthMode.Auto,
        "pat" => AuthMode.Pat,
        "integrated" => AuthMode.Integrated,
        "ntlm" => AuthMode.Ntlm,
        _ => throw new ArgumentException($"'{value}' is not a valid auth mode.", nameof(value)),
    };

    /// <summary>
    /// Resolves a required setting: flag first, then environment variable, then fail.
    /// <para>
    /// There is deliberately no built-in default. A default server address is one
    /// organisation's internal detail, and a wrong one turns a typo into a silent
    /// query against somebody else's server instead of an error.
    /// </para>
    /// </summary>
    /// <exception cref="MissingSettingException">Neither source supplied a value.</exception>
    internal static string Require(string? flagValue, string environmentVariable, string flagName)
    {
        if (!string.IsNullOrWhiteSpace(flagValue))
        {
            return flagValue;
        }

        var fromEnvironment = Environment.GetEnvironmentVariable(environmentVariable);
        return !string.IsNullOrWhiteSpace(fromEnvironment)
            ? fromEnvironment
            : throw new MissingSettingException(
                $"no value for {flagName}. Pass {flagName} <VALUE> or set ${environmentVariable}.");
    }

    /// <summary>
    /// Maps the verbosity letters onto Serilog levels, unchanged from the prior toolset,
    /// so existing scripts keep working.
    /// </summary>
    public static LogEventLevel ParseVerbosity(string letter) => letter switch
    {
        "d" => LogEventLevel.Debug,
        "v" => LogEventLevel.Verbose,
        "i" => LogEventLevel.Information,
        "w" => LogEventLevel.Warning,
        "e" => LogEventLevel.Error,
        "f" => LogEventLevel.Fatal,
        _ => throw new ArgumentException($"'{letter}' is not a valid verbosity.", nameof(letter)),
    };

    /// <summary>
    /// A non-terminal stdout forces JSON unless the caller asked for something
    /// specific, so piping plumb never emits a table meant for a terminal — and
    /// never opens a TUI.
    /// </summary>
    public static string ResolveFormat(string requested, bool explicitlySet, bool isTty)
        => !isTty && !explicitlySet ? "json" : requested;
}

/// <summary>A required setting that neither the flag nor the environment supplied.</summary>
internal sealed class MissingSettingException(string message) : PlumbException(message);

internal sealed record GlobalSettings(
    string DevOps,
    string Collection,
    string LogFile,
    LogEventLevel LogLevel,
    string Format,
    bool Yes,
    string? ApiVersion,
    bool ShowApiVersion,
    AuthMode Auth,
    string? Pat,
    string? User,
    string? Password,
    bool Tui);
