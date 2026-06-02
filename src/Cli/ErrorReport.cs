namespace Plumb.Cli;

using System.Net;
using System.Text;
using System.Text.Json;

using Refit;

/// <summary>
/// Turns a failure into something a person can act on.
/// </summary>
/// <remarks>
/// Two parts, always both. An explanation in plain English says what the failure
/// means and what to do about it; the server's own message is reproduced
/// verbatim underneath.
/// <para>
/// Neither is sufficient alone. An explanation without the original is a
/// paraphrase you cannot search for or paste into a support ticket, and it is
/// wrong the moment the server starts saying something we did not anticipate.
/// The original without an explanation is what a stack trace already was.
/// </para>
/// </remarks>
internal static class ErrorReport
{
    /// <summary>The explanation, in plain English.</summary>
    internal static string Explain(HttpStatusCode status) => status switch
    {
        // 401 is ambiguous on Azure DevOps: returned both for bad credentials
        // and for a valid token missing a scope. Naming only one sends people
        // down the wrong path.
        HttpStatusCode.Unauthorized =>
            "Unauthorized. Either the credentials are wrong, or they are valid and lack the scope "
            + "this call needs. Variable groups need vso.variablegroups_read, which the code, "
            + "boards and build scopes do not cover.",

        HttpStatusCode.Forbidden =>
            "Forbidden. The credentials were accepted, so this is a permission on the account "
            + "rather than a missing token scope.",

        HttpStatusCode.NotFound =>
            "Not found. Usually the URL rather than the resource: check that --devops and "
            + "--collection match the server, and note that on-premises needs the collection "
            + "segment while the cloud does not.",

        HttpStatusCode.BadRequest =>
            "Bad request. Often the api-version: the server may not support the one sent, or it "
            + "may support it and want a different request shape. Run plumb doctor to see what "
            + "this server actually released.",

        HttpStatusCode.Conflict =>
            "Conflict. Something with that name or id already exists.",

        HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout =>
            "The server did not answer in time.",

        _ => "The request failed.",
    };

    /// <summary>
    /// The server's own words, unaltered.
    /// </summary>
    /// <remarks>
    /// Azure DevOps returns a JSON body with a <c>message</c> field for most
    /// failures, and an HTML error page for some. The message is preferred
    /// because it is the sentence a search engine or a support ticket wants; the
    /// raw body is the fallback rather than nothing.
    /// </remarks>
    internal static string? Original(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var trimmed = content.Trim();

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("message", out var message))
            {
                var text = message.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON. An HTML error page, most likely, which is still better
            // than telling the user nothing.
        }

        // Truncated, because an IIS error page is several hundred lines of CSS
        // and the useful part is at the top. The log has the whole thing.
        return trimmed.Length > 400 ? trimmed[..400] + " ..." : trimmed;
    }

    /// <summary>The full report: explanation, request, and the server's message.</summary>
    internal static string Format(ApiException ex)
    {
        var report = new StringBuilder();
        report.Append("plumb: ").AppendLine(Explain(ex.StatusCode));
        report.Append("  request:  ").Append(ex.HttpMethod.Method).Append(' ').AppendLine(ex.Uri?.ToString());
        report.Append("  response: ").Append((int)ex.StatusCode).Append(' ').AppendLine(ex.StatusCode.ToString());

        if (Original(ex.Content) is { } original)
        {
            report.AppendLine("  server:   " + original.ReplaceLineEndings("\n            "));
        }

        report.Append("  Run with -v d for the full exchange in the log file.");
        return report.ToString();
    }
}
