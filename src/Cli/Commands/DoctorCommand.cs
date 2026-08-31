namespace Plumb.Cli.Commands;

using System.CommandLine;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using Plumb.AzureDevOps.Api.Versioning;

/// <summary>
/// <c>plumb doctor</c> — asks the server which api-versions it supports, reports
/// the answer, and caches it for every later command.
/// </summary>
internal static class DoctorCommand
{
    public static Command Build()
    {
        var noCache = new Option<bool>("--no-cache")
        {
            Description = "Probe and print, but do not write the result to the cache.",
        };
        var clear = new Option<bool>("--clear-cache")
        {
            Description = "Delete this server's cached versions and exit.",
        };
        var deep = new Option<bool>("--deep")
        {
            Description = "Issue the real read calls instead of only asking what is supported.",
        };
        var project = new Option<string?>("--project", "-p")
        {
            Description = "Project to read from when probing with --deep.",
        };
        var includeWrites = new Option<bool>("--include-writes")
        {
            Description = "Also probe the write endpoints. Requires --scratch-project.",
        };
        var scratch = new Option<string?>("--scratch-project")
        {
            Description = "Project the write probe may create and delete a throwaway group in.",
        };

        var command = new Command(
            "doctor",
            "Discovers which api-versions this server supports, and caches the result.");
        command.Add(noCache);
        command.Add(clear);
        command.Add(deep);
        command.Add(project);
        command.Add(includeWrites);
        command.Add(scratch);

        command.SetAction(async (parse, cancellationToken) =>
        {
            var settings = GlobalOptions.Bind(parse, Console.IsOutputRedirected);
            var cache = new VersionCache();

            if (parse.GetValue(clear))
            {
                Console.WriteLine(
                    cache.Clear(settings.DevOps)
                        ? $"Cleared {cache.PathFor(settings.DevOps)}"
                        : "Nothing cached for this server.");
                return 0;
            }

            var wantsWrites = parse.GetValue(includeWrites);
            var scratchProject = parse.GetValue(scratch);

            // Two flags, deliberately. Probing a write means performing one, and
            // a single flag is easy to add to a script and forget. The second
            // forces the caller to name where the damage would go.
            if (wantsWrites && string.IsNullOrWhiteSpace(scratchProject))
            {
                await Console.Error.WriteLineAsync(
                    "plumb: --include-writes also needs --scratch-project <NAME>. "
                    + "Probing a write creates and deletes a variable group, so it will not "
                    + "guess which project to do that in.");
                return 1;
            }

            await using var provider = AppServices.Build(settings);

            List<ProbeResult> results;

            if (parse.GetValue(deep))
            {
                var target = parse.GetValue(project) ?? scratchProject;
                if (string.IsNullOrWhiteSpace(target))
                {
                    await Console.Error.WriteLineAsync(
                        "plumb: --deep needs --project <NAME> to read from.");
                    return 1;
                }

                var deepProbe = provider.GetRequiredService<DeepProbe>();
                results = [.. await deepProbe.RunAsync(settings.Collection, target, cancellationToken)];
            }
            else
            {
                var probe = provider.GetRequiredService<ApiVersionProbe>();
                results = [.. await probe.RunAsync(settings.Collection, cancellationToken)];
            }

            if (wantsWrites)
            {
                var writeProbe = provider.GetRequiredService<WriteProbe>();
                var writes = await writeProbe.RunAsync(settings.Collection, scratchProject!, cancellationToken);

                // Replace the read-side verdict for the write endpoints: an
                // actual write is better evidence than anything inferred.
                results = [.. results.Where(r => writes.All(w => w.EndpointId != r.EndpointId)), .. writes];
            }

            if (settings.Tui)
            {
                Plumb.Cli.Tui.TuiApp.RunDoctor(results, settings.DevOps);
                return results.Any(r => r.Status == ProbeStatus.SchemaDrift) ? 2 : 0;
            }

            if (settings.Format == "json")
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    results.Select(r => new
                    {
                        endpoint = r.EndpointId,
                        status = r.Status.ToString(),
                        selected = r.Selected,
                        serverMin = r.Server?.MinVersion,
                        serverReleased = r.Server?.ReleasedVersion,
                        serverMax = r.Server?.MaxVersion,
                        detail = r.Detail,
                    }),
                    new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                WriteTable(Console.Out, results);
            }

            if (!parse.GetValue(noCache))
            {
                var written = cache.Write(settings.DevOps, results);
                Console.Error.WriteLine(
                    written
                        ? $"cached to {cache.PathFor(settings.DevOps)}"
                        : "could not write the cache; later commands will use the manifest defaults");
            }

            // Drift is the finding this whole feature exists for, so it fails
            // the command even though every other endpoint may be fine.
            if (results.Any(r => r.Status == ProbeStatus.SchemaDrift))
            {
                await Console.Error.WriteLineAsync(
                    "plumb: schema drift — a version this server accepts returns a body that no "
                    + "longer fits our model. Pin the endpoint or update the model.");
                return 2;
            }

            // A server that answered nothing usable is a failed diagnosis, and a
            // diagnostic that exits 0 having found nothing is not much of one.
            return results.Any(r => r.Status == ProbeStatus.Ok) ? 0 : 1;
        });

        return command;
    }

    private static void WriteTable(TextWriter output, IReadOnlyList<ProbeResult> results)
    {
        string[] headers = ["ENDPOINT", "STATUS", "USING", "SERVER MIN", "SERVER RELEASED", "NOTE"];
        var rows = results
            .Select(r => new[]
            {
                r.EndpointId,
                r.Glyph,
                r.Selected ?? "-",
                r.Server?.MinVersion ?? "-",
                r.Server?.ReleasedVersion ?? "-",
                r.Detail ?? string.Empty,
            })
            .ToList();

        var widths = headers
            .Select((h, i) => rows.Select(row => row[i].Length).Append(h.Length).Max())
            .ToArray();

        output.WriteLine(string.Join("  ", headers.Select((h, i) => h.PadRight(widths[i]))).TrimEnd());
        output.WriteLine(string.Join("  ", widths.Select(w => new string('-', w))).TrimEnd());
        foreach (var row in rows)
        {
            output.WriteLine(string.Join("  ", row.Select((c, i) => c.PadRight(widths[i]))).TrimEnd());
        }
    }
}
