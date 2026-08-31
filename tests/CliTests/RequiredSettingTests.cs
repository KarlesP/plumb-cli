namespace Plumb.Cli.Tests;

using System;

using Plumb.Cli;

using Xunit;

/// <summary>
/// Resolution of settings that have no default. The absence of a default is the
/// point: a built-in server address is one organisation's internal detail, and a
/// wrong one turns a typo into a silent query against somebody else's server.
/// </summary>
public class RequiredSettingTests
{
    private const string Variable = "PLUMB_TEST_SETTING";

    [Fact]
    public void Flag_wins_over_environment()
    {
        using var _ = new EnvironmentVariable(Variable, "from-environment");
        Assert.Equal("from-flag", GlobalOptions.Require("from-flag", Variable, "--flag"));
    }

    [Fact]
    public void Falls_back_to_environment()
    {
        using var _ = new EnvironmentVariable(Variable, "from-environment");
        Assert.Equal("from-environment", GlobalOptions.Require(null, Variable, "--flag"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_flag_falls_through_to_environment(string? flag)
    {
        using var _ = new EnvironmentVariable(Variable, "from-environment");
        Assert.Equal("from-environment", GlobalOptions.Require(flag, Variable, "--flag"));
    }

    [Fact]
    public void Blank_environment_is_not_a_value()
    {
        using var _ = new EnvironmentVariable(Variable, "   ");
        Assert.Throws<MissingSettingException>(() => GlobalOptions.Require(null, Variable, "--flag"));
    }

    /// <summary>The message has to name both ways to supply the value, or it is not actionable.</summary>
    [Fact]
    public void Failure_names_the_flag_and_the_variable()
    {
        using var _ = new EnvironmentVariable(Variable, null);
        var ex = Assert.Throws<MissingSettingException>(
            () => GlobalOptions.Require(null, Variable, "--devops"));

        Assert.Contains("--devops", ex.Message);
        Assert.Contains(Variable, ex.Message);
    }

    /// <summary>Sets an environment variable for the duration of one test, then restores it.</summary>
    private sealed class EnvironmentVariable : IDisposable
    {
        private readonly string name;
        private readonly string? original;

        public EnvironmentVariable(string name, string? value)
        {
            this.name = name;
            this.original = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(this.name, this.original);
    }
}
