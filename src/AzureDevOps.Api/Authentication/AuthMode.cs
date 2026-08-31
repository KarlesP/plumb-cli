namespace Plumb.AzureDevOps.Api.Authentication;

/// <summary>How a request proves who it is.</summary>
/// <remarks>
/// Three modes, not two. <see cref="Integrated"/> only works when the calling
/// process and the server share an identity domain — true inside the client's
/// network, false for a workgroup test server or any non-Windows caller. That
/// gap is why <see cref="Ntlm"/> exists as a first-class mode rather than a
/// workaround.
/// </remarks>
public enum AuthMode
{
    /// <summary>Pick the first mode that has what it needs. See <c>AuthenticatorFactory</c>.</summary>
    Auto,

    /// <summary>Personal access token, sent as HTTP Basic with an empty user name.</summary>
    Pat,

    /// <summary>The current Windows identity. Requires a shared domain.</summary>
    Integrated,

    /// <summary>An explicit user name and password, negotiated as NTLM.</summary>
    Ntlm,
}
