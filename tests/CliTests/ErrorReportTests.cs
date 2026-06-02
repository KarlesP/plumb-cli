namespace Plumb.Cli.Tests;

using Plumb.Cli;

using Xunit;

/// <summary>
/// Failures have to be actionable. That needs both halves: an explanation a
/// person can act on, and the server's own words so the failure can be searched
/// for, quoted in a ticket, and recognised when it is something we did not
/// anticipate.
/// </summary>
public class ErrorReportTests
{
    [Fact]
    public void Prefers_the_servers_message_field()
        => Assert.Equal(
            "The requested REST API version of 9.9 is out of range for this server.",
            ErrorReport.Original(
                """{"$id":"1","message":"The requested REST API version of 9.9 is out of range for this server.","typeName":"VssVersionNotSupportedException"}"""));

    /// <summary>An HTML error page is worse than a message and better than nothing.</summary>
    [Fact]
    public void Falls_back_to_the_raw_body()
        => Assert.StartsWith("<!DOCTYPE html", ErrorReport.Original("<!DOCTYPE html><html>...</html>"));

    /// <summary>An IIS error page is mostly CSS; the log keeps the whole thing.</summary>
    [Fact]
    public void Truncates_a_very_long_body()
    {
        var original = ErrorReport.Original(new string('x', 2000));

        Assert.NotNull(original);
        Assert.True(original!.Length < 500);
        Assert.EndsWith("...", original);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_body_is_no_message_rather_than_an_empty_line(string? content)
        => Assert.Null(ErrorReport.Original(content));

    /// <summary>
    /// 401 on Azure DevOps means either wrong credentials or a missing scope,
    /// and the status code cannot tell them apart. Naming one sends people down
    /// the wrong path.
    /// </summary>
    [Fact]
    public void Unauthorized_names_both_causes()
    {
        var text = ErrorReport.Explain(System.Net.HttpStatusCode.Unauthorized);

        Assert.Contains("credentials", text);
        Assert.Contains("scope", text);
    }

    /// <summary>A 404 here is almost always the URL, not a missing resource.</summary>
    [Fact]
    public void Not_found_points_at_the_url()
    {
        var text = ErrorReport.Explain(System.Net.HttpStatusCode.NotFound);

        Assert.Contains("--collection", text);
        Assert.Contains("collection segment", text);
    }

    [Fact]
    public void Bad_request_points_at_the_api_version()
        => Assert.Contains("api-version", ErrorReport.Explain(System.Net.HttpStatusCode.BadRequest));

    /// <summary>Every status must say something, including ones not listed.</summary>
    [Theory]
    [InlineData(System.Net.HttpStatusCode.InternalServerError)]
    [InlineData(System.Net.HttpStatusCode.ServiceUnavailable)]
    [InlineData(System.Net.HttpStatusCode.Forbidden)]
    public void Every_status_gets_an_explanation(System.Net.HttpStatusCode status)
        => Assert.False(string.IsNullOrWhiteSpace(ErrorReport.Explain(status)));
}
