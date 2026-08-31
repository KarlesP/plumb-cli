namespace Plumb.AzureDevOps.Api.Authentication;

using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Applies the per-request half of an <see cref="IAuthenticator"/>.
/// </summary>
/// <remarks>
/// Deliberately the innermost handler, below the logging handler. Requests flow
/// outward-in, so the logger sees the request <em>before</em> the token is
/// attached and a personal access token can never reach the log file, at any
/// verbosity. Reordering these two handlers would leak credentials to disk.
/// </remarks>
public sealed class AuthenticatingHandler(IAuthenticator authenticator) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        authenticator.Apply(request.Headers);
        return base.SendAsync(request, cancellationToken);
    }
}
