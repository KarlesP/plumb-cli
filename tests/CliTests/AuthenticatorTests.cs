namespace Plumb.Cli.Tests;

using System;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;

using Plumb.AzureDevOps.Api.Authentication;

using Xunit;

/// <summary>
/// Credential resolution. Picking the wrong mode does not fail loudly — it
/// authenticates as the wrong identity and the mistake shows up in someone
/// else's audit log, so the resolution order is worth pinning down.
/// </summary>
public class AuthenticatorTests
{
    private static bool OnWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    [Fact]
    public void Auto_prefers_a_token()
        => Assert.Equal(
            AuthMode.Pat,
            AuthenticatorFactory.Create(AuthMode.Auto, "tok", @"DOM\user", "pw").Mode);

    [Fact]
    public void Auto_falls_back_to_explicit_credentials_before_integrated()
        => Assert.Equal(
            AuthMode.Ntlm,
            AuthenticatorFactory.Create(AuthMode.Auto, null, @"DOM\user", "pw").Mode);

    [Fact]
    public void Auto_falls_back_to_integrated_last()
    {
        if (!OnWindows)
        {
            Assert.Throws<AuthenticationSetupException>(
                () => AuthenticatorFactory.Create(AuthMode.Auto, null, null, null));
            return;
        }

        Assert.Equal(AuthMode.Integrated, AuthenticatorFactory.Create(AuthMode.Auto, null, null, null).Mode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Explicit_pat_without_a_token_is_an_error(string? token)
    {
        var ex = Assert.Throws<AuthenticationSetupException>(
            () => AuthenticatorFactory.Create(AuthMode.Pat, token, null, null));

        // The message must name both ways to supply it, or it is not actionable.
        Assert.Contains("--pat", ex.Message);
        Assert.Contains("PLUMB_PAT", ex.Message);
    }

    /// <summary>
    /// An explicit mode must never silently fall through to another one. A caller
    /// who asked for a PAT and got integrated auth is authenticated as the wrong
    /// identity without being told.
    /// </summary>
    [Fact]
    public void Explicit_mode_never_falls_through()
    {
        Assert.Throws<AuthenticationSetupException>(
            () => AuthenticatorFactory.Create(AuthMode.Pat, null, @"DOM\user", "pw"));
        Assert.Throws<AuthenticationSetupException>(
            () => AuthenticatorFactory.Create(AuthMode.Ntlm, "tok", null, null));
    }

    [Fact]
    public void Pat_is_basic_with_an_empty_user_name()
    {
        using var request = new HttpRequestMessage();
        new PatAuthenticator("tok").Apply(request.Headers);

        var expected = Convert.ToBase64String(Encoding.ASCII.GetBytes(":tok"));
        Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
        Assert.Equal(expected, request.Headers.Authorization?.Parameter);
    }

    [Theory]
    [InlineData(@"WIN-BOX\Administrator", "WIN-BOX", "Administrator")]
    [InlineData("Administrator", "", "Administrator")]
    [InlineData(@"a\b\c", "a", @"b\c")]
    public void Splits_domain_from_user(string input, string domain, string name)
        => Assert.Equal((domain, name), NtlmAuthenticator.Split(input));

    [Fact]
    public void Ntlm_configures_handler_credentials_not_a_header()
    {
        using var handler = new HttpClientHandler();
        using var request = new HttpRequestMessage();
        var authenticator = new NtlmAuthenticator(@"WIN-BOX\Administrator", "pw");

        authenticator.Configure(handler);
        authenticator.Apply(request.Headers);

        Assert.NotNull(handler.Credentials);
        Assert.Null(request.Headers.Authorization);
    }
}
