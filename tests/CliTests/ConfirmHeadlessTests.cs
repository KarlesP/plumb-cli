namespace Plumb.Cli.Tests;

using System.Collections.Generic;
using System.IO;

using Plumb.Cli;
using Plumb.Cli.Commands;

using Xunit;

/// <summary>
/// The headless replace confirmation. This is the only thing standing between a
/// query and a bulk write when the caller did not pass <c>--yes</c>, so the
/// default has to be "no" for every answer that is not an explicit yes.
/// </summary>
public class ConfirmHeadlessTests
{
    private static readonly IReadOnlyList<VariableRow> Rows =
    [
        new VariableRow("Payments", "Payments_DEV_web01", "AiTags", "enabled", false),
        new VariableRow("Payments", "Payments_DEV_web01", "ApiKey", "hunter2", true),
    ];

    [Theory]
    [InlineData("y")]
    [InlineData("Y")]
    [InlineData(" y ")]
    public void Accepts_only_an_explicit_yes(string answer)
        => Assert.True(Confirm(answer));

    [Theory]
    [InlineData("n")]
    [InlineData("")]
    [InlineData("yes")]      // deliberately not accepted: exact "y" or nothing happens
    [InlineData("Ναι")]
    [InlineData("у")]   // Cyrillic u, looks like y
    public void Rejects_everything_else(string answer)
        => Assert.False(Confirm(answer));

    /// <summary>An exhausted reader returns null, which must not read as consent.</summary>
    [Fact]
    public void Rejects_end_of_input()
        => Assert.False(
            VariableCommands.ConfirmHeadless(TextReader.Null, TextWriter.Null, Rows, "new"));

    [Fact]
    public void Prints_the_plan_before_asking()
    {
        var output = new StringWriter();
        VariableCommands.ConfirmHeadless(new StringReader("n"), output, Rows, "new-value");
        var text = output.ToString();

        Assert.Contains("Plan: set 2 variable(s) to 'new-value'.", text);
        Assert.Contains("Payments_DEV_web01", text);
        Assert.Contains("Apply to all 2?", text);
    }

    /// <summary>Secrets are masked here too — the plan is rendered output like any other.</summary>
    [Fact]
    public void Never_prints_a_secret_value()
    {
        var output = new StringWriter();
        VariableCommands.ConfirmHeadless(new StringReader("n"), output, Rows, "new");
        var text = output.ToString();

        Assert.DoesNotContain("hunter2", text);
        Assert.Contains(VariableRow.SecretPlaceholder, text);
    }

    private static bool Confirm(string answer)
        => VariableCommands.ConfirmHeadless(
            new StringReader(answer), TextWriter.Null, Rows, "new");
}
