namespace Plumb.Cli;

using Plumb.AzureDevOps.Api;
using Plumb.AzureDevOps.Api.Authentication;
using Plumb.AzureDevOps.Api.Helpers;
using Plumb.AzureDevOps.Api.Versioning;
using Plumb.CliServices.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Refit;

using Serilog;

/// <summary>
/// Composition root.
/// </summary>
internal static class AppServices
{
    /// <summary>
    /// An authenticated client for the probes, below the api-version handler.
    /// </summary>
    /// <remarks>
    /// The probes choose their own versions — that is the entire job — so routing
    /// them through the handler that imposes one would measure the handler rather
    /// than the server. OPTIONS carries no api-version at all.
    /// </remarks>
    private static HttpClient ProbeClient(GlobalSettings settings, IAuthenticator authenticator)
    {
        var socket = new HttpClientHandler { AllowAutoRedirect = true };
        authenticator.Configure(socket);

        return new HttpClient(new AuthenticatingHandler(authenticator) { InnerHandler = socket })
        {
            BaseAddress = new Uri(settings.DevOps),
            Timeout = TimeSpan.FromSeconds(120),
        };
    }

    /// <summary>
    /// Builds the service provider for one invocation.
    /// <para>
    /// the prior toolset resolved the API base URL by scanning a hard-coded array of
    /// settings types until one had a non-empty <c>AzUri</c>, which threw at
    /// runtime whenever a new settings class was added and forgotten. Here the
    /// URL is a plain parameter: parsing has already happened by this point, so
    /// there is nothing to discover.
    /// </para>
    /// </summary>
    public static ServiceProvider Build(GlobalSettings settings)
    {
        var serilog = new LoggerConfiguration()
            .MinimumLevel.Is(settings.LogLevel)

            // The log goes to a file, never to the console: writing to stdout or
            // stderr while Terminal.Gui owns the alternate screen corrupts it,
            // and in headless mode it would contaminate piped output.
            .WriteTo.File(settings.LogFile)
            .CreateLogger();

        return new ServiceCollection()
            .AddSingleton<HttpLoggingHandler>()

            // The probe talks to the same server with the same credentials, but
            // below the version handler: OPTIONS carries no api-version, and
            // routing it through the handler that adds one would change the
            // request the probe is meant to measure.
            .AddSingleton(sp =>
            {
                var authenticator = sp.GetRequiredService<IAuthenticator>();
                var socket = new HttpClientHandler { AllowAutoRedirect = true };
                authenticator.Configure(socket);

                return new ApiVersionProbe(ProbeClient(settings, authenticator));
            })
            .AddSingleton(sp => new DeepProbe(
                ProbeClient(settings, sp.GetRequiredService<IAuthenticator>())))
            .AddSingleton(sp => new WriteProbe(
                ProbeClient(settings, sp.GetRequiredService<IAuthenticator>())))
            .AddSingleton(AuthenticatorFactory.Create(
                settings.Auth, settings.Pat, settings.User, settings.Password))
            .AddSingleton(sp => new RefitSettings
            {
                ContentSerializer = AzDevOpsApiHelpers.Serializer,
                HttpMessageHandlerFactory = () =>
                {
                    var authenticator = sp.GetRequiredService<IAuthenticator>();

                    var socket = new HttpClientHandler { AllowAutoRedirect = true };
                    authenticator.Configure(socket);

                    // Order matters. Requests flow outward-in:
                    //   logging -> api-version -> auth -> socket
                    // Logging is outermost so it never sees the credential the
                    // authenticator attaches. The version handler sits above auth
                    // so the URL it reports is the one actually sent.
                    // Cached probe results, when there are any. A miss simply
                    // falls back to the manifest, so a first run still works.
                    var cached = new VersionCache().Read(settings.DevOps)?.Versions;

                    var logging = sp.GetRequiredService<HttpLoggingHandler>();
                    logging.InnerHandler = new ApiVersionHandler(
                        new ApiVersionPolicy(settings.ApiVersion, cached),
                        settings.ShowApiVersion ? Console.Error : null)
                    {
                        InnerHandler = new AuthenticatingHandler(authenticator)
                        {
                            InnerHandler = socket,
                        },
                    };
                    return logging;
                },
            })
            .AddSingleton(sp => RestService.For<IAzureDevOpsApi>(
                settings.DevOps,
                sp.GetRequiredService<RefitSettings>()))
            .AddSingleton<AzureDevOpsApiWrapper>()
            .AddScoped<VariableSearchService>()
            .AddScoped<VariableReplaceService>()
            .AddLogging(builder => builder.AddSerilog(serilog, dispose: true))
            .BuildServiceProvider();
    }
}
