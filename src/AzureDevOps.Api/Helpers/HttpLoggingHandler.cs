namespace Plumb.AzureDevOps.Api.Helpers
{
  using System;
  using System.Collections.Generic;
  using System.Diagnostics;
  using System.Linq;
  using System.Text;
  using System.Threading.Tasks;

  using Microsoft.Extensions.Logging;
  using Microsoft.Extensions.Logging.Abstractions;

  using Serilog;
  using Serilog.Context;

  public class HttpLoggingHandler : DelegatingHandler
  {
    private const string CorrelationHeader = "X-Correlation-ID";
    private static readonly Uri DefaultUri = new("about:local");
    private readonly ILogger<HttpLoggingHandler> logger;

    public HttpLoggingHandler(ILogger<HttpLoggingHandler>? logger)
    {
      this.logger = logger ?? NullLogger<HttpLoggingHandler>.Instance;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
      HttpRequestMessage? request,
      CancellationToken cancellationToken)
    {
      if (request == null)
      {
        throw new ArgumentNullException(nameof(request));
      }

      var correlation = string.Empty;
      var headers = request.Headers
        .Where(x => x.Value.Any())
        .ToDictionary(x => x.Key, x => x.Value.First());

      if (!headers.ContainsKey(CorrelationHeader))
      {
        correlation = Guid.NewGuid().ToString();
        request.Headers.Add(CorrelationHeader, correlation);
      }

      logger.BeginRequest(request.Method, request.RequestUri ?? DefaultUri);
      using var correlationContext = LogContext.PushProperty("Correlation", correlation);
      var watch = Stopwatch.StartNew();

      var response = await base.SendAsync(request, cancellationToken);
      watch.Stop();

      logger.CompleteRequest(watch.Elapsed.TotalMilliseconds, response.StatusCode);

      return response;
    }
  }
}
