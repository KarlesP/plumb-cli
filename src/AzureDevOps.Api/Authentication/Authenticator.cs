namespace Plumb.AzureDevOps.Api.Authentication;

using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Applies one authentication scheme to the outgoing HTTP pipeline.
/// </summary>
/// <remarks>
/// Two schemes exist and they attach at different layers, which is the whole
/// reason for this abstraction. A PAT is a request header; NTLM and integrated
/// auth are handler-level credentials that answer a 401 challenge. A single
/// "add a header" hook could not express the second kind.
/// </remarks>
public interface IAuthenticator
{
    /// <summary>The mode this instance implements, for diagnostics and logging.</summary>
    AuthMode Mode { get; }

    /// <summary>Configures the handler. Called once, before the first request.</summary>
    void Configure(HttpClientHandler handler);

    /// <summary>Adds per-request headers. Called for every request.</summary>
    void Apply(HttpRequestHeaders headers);
}

/// <summary>Personal access token, sent as HTTP Basic with an empty user name.</summary>
public sealed class PatAuthenticator(string token) : IAuthenticator
{
    private readonly string header =
        Convert.ToBase64String(Encoding.ASCII.GetBytes($":{token}"));

    public AuthMode Mode => AuthMode.Pat;

    public void Configure(HttpClientHandler handler)
    {
        // Nothing to configure: a PAT is a header, not a credential the handler
        // negotiates with.
    }

    public void Apply(HttpRequestHeaders headers)
        => headers.Authorization = new AuthenticationHeaderValue("Basic", this.header);
}

/// <summary>The current Windows identity. Requires a shared identity domain.</summary>
public sealed class IntegratedAuthenticator : IAuthenticator
{
    public AuthMode Mode => AuthMode.Integrated;

    public void Configure(HttpClientHandler handler) => handler.UseDefaultCredentials = true;

    public void Apply(HttpRequestHeaders headers)
    {
        // The handler answers the challenge; there is no header to set here.
    }
}

/// <summary>An explicit user name and password, negotiated as NTLM.</summary>
/// <remarks>
/// The mode that works everywhere: workgroup machines, cross-domain callers, and
/// anywhere the caller is not the identity the server should see.
/// </remarks>
public sealed class NtlmAuthenticator(string user, string password) : IAuthenticator
{
    public AuthMode Mode => AuthMode.Ntlm;

    public void Configure(HttpClientHandler handler)
    {
        // DOMAIN\user and user@domain both reach here; NetworkCredential parses
        // the first form itself, so only the bare form needs splitting.
        var (domain, name) = Split(user);
        handler.Credentials = string.IsNullOrEmpty(domain)
            ? new NetworkCredential(name, password)
            : new NetworkCredential(name, password, domain);
    }

    public void Apply(HttpRequestHeaders headers)
    {
        // Negotiated by the handler on the 401 challenge.
    }

    /// <summary>
    /// Splits <c>DOMAIN\user</c> into its parts. A value with no backslash is a
    /// bare user name with no domain, which is what a workgroup machine wants.
    /// Only the first backslash separates.
    /// </summary>
    public static (string Domain, string Name) Split(string value)
    {
        var slash = value.IndexOf('\\');
        return slash < 0
            ? (string.Empty, value)
            : (value[..slash], value[(slash + 1)..]);
    }
}

/// <summary>Chooses an authenticator from what the caller actually supplied.</summary>
public static class AuthenticatorFactory
{
    /// <summary>
    /// Resolves <paramref name="mode"/> against the available credentials.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="AuthMode.Auto"/> tries PAT, then explicit NTLM credentials,
    /// then integrated — cheapest and most portable first.
    /// </para>
    /// <para>
    /// An explicit mode whose credentials are missing is an error rather than a
    /// silent fall-through to something else: a caller who asked for a PAT and
    /// gets integrated auth instead is authenticated as the wrong identity, and
    /// finds out from the audit log.
    /// </para>
    /// </remarks>
    /// <exception cref="AuthenticationSetupException">The mode cannot be satisfied.</exception>
    public static IAuthenticator Create(AuthMode mode, string? pat, string? user, string? password)
    {
        var hasPat = !string.IsNullOrWhiteSpace(pat);
        var hasUser = !string.IsNullOrWhiteSpace(user);

        return mode switch
        {
            AuthMode.Pat => hasPat
                ? new PatAuthenticator(pat!)
                : throw new AuthenticationSetupException(
                    "--auth pat needs a token. Pass --pat <TOKEN> or set $PLUMB_PAT."),

            AuthMode.Ntlm => hasUser
                ? new NtlmAuthenticator(user!, password ?? string.Empty)
                : throw new AuthenticationSetupException(
                    "--auth ntlm needs a user name. Pass --user <DOMAIN\\USER>."),

            AuthMode.Integrated => IntegratedIsAvailable
                ? new IntegratedAuthenticator()
                : throw new AuthenticationSetupException(
                    "--auth integrated is only available on Windows. Use --pat or --user instead."),

            _ => Auto(hasPat, pat, hasUser, user, password),
        };
    }

    private static bool IntegratedIsAvailable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    private static IAuthenticator Auto(
        bool hasPat, string? pat, bool hasUser, string? user, string? password)
    {
        if (hasPat)
        {
            return new PatAuthenticator(pat!);
        }

        if (hasUser)
        {
            return new NtlmAuthenticator(user!, password ?? string.Empty);
        }

        return IntegratedIsAvailable
            ? new IntegratedAuthenticator()
            : throw new AuthenticationSetupException(
                "no credentials. Pass --pat <TOKEN>, set $PLUMB_PAT, or pass --user and --password.");
    }
}

/// <summary>The requested authentication mode cannot be satisfied.</summary>
public sealed class AuthenticationSetupException(string message) : PlumbException(message);
