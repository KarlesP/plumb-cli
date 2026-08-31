namespace Plumb.Cli.Tests;

using Plumb.Cli;
using Plumb.Cli.Rendering;

using Xunit;

public class OutputWriterTests
{
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("has,comma", "\"has,comma\"")]
    [InlineData("has\"quote", "\"has\"\"quote\"")]
    [InlineData("has\nnewline", "\"has\nnewline\"")]
    public void EscapeQuotesOnlyWhenItHasTo(string input, string expected)
        => Assert.Equal(expected, OutputWriter.Escape(input));

    [Fact]
    public void SecretsAreNeverRendered()
    {
        var rows = new List<VariableRow>
        {
            new("Proj", "Group", "Password", "hunter2", IsSecret: true),
        };

        foreach (var format in new[] { "table", "json", "csv" })
        {
            var writer = new StringWriter();
            OutputWriter.Write(writer, rows, format);
            var output = writer.ToString();

            Assert.DoesNotContain("hunter2", output, StringComparison.Ordinal);
            Assert.Contains(VariableRow.SecretPlaceholder, output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TableColumnsAlignAndDoNotTrailWhitespace()
    {
        var rows = new List<VariableRow>
        {
            new("Short", "G1", "Key", "V", IsSecret: false),
            new("MuchLongerProject", "G2", "OtherKey", "Value", IsSecret: false),
        };

        var writer = new StringWriter();
        OutputWriter.WriteTable(writer, rows);
        var lines = writer.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        // Header, separator, two rows.
        Assert.Equal(4, lines.Length);
        Assert.All(lines, line => Assert.Equal(line.TrimEnd(), line));

        // The second column starts at the same offset on every line.
        var offsets = lines.Skip(2).Select(l => l.IndexOf("G", StringComparison.Ordinal)).Distinct();
        Assert.Single(offsets);
    }

    [Fact]
    public void EmptyResultsSaySoInsteadOfPrintingAnEmptyTable()
    {
        var writer = new StringWriter();
        OutputWriter.WriteTable(writer, []);
        Assert.Contains("No matching variables", writer.ToString(), StringComparison.Ordinal);
    }
}
