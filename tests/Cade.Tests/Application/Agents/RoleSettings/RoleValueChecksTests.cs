using System.Globalization;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Tests.Application.Agents.RoleSettings;

public sealed class RoleValueChecksTests
{
    private static readonly RoleValues Writer = new(
        Model: "claude-sonnet-5-6", Effort: "high", MaxTurns: 30, MaxBudgetUsd: 2, TimeoutSeconds: 2400);

    [Fact]
    public void Values_of_today_break_nothing()
    {
        RoleValues[] today =
        [
            Writer,
            new(Model: "claude-sonnet-5-6", Effort: "high", MaxTurns: 15, MaxBudgetUsd: 1, TimeoutSeconds: 600),
            new(Model: "claude-opus-5-6", Effort: "high", MaxTurns: 40, MaxBudgetUsd: 3, TimeoutSeconds: 1800),
            new(Model: "claude-sonnet-5-6", Effort: "high", MaxTurns: 40, MaxBudgetUsd: 4, TimeoutSeconds: 1800),
            new(Model: "claude-sonnet-5-6", Effort: "high", MaxTurns: 25, MaxBudgetUsd: 2, TimeoutSeconds: 1200),
        ];

        Assert.All(today, values =>
        {
            Assert.Empty(RoleValueChecks.BrokenBy(values));
            Assert.Empty(RoleValueChecks.BrokenByRow(values, values.Model));
        });
    }

    [Theory]
    [InlineData("", "high", 30, "2", 2400, "Model", "must not be empty")]
    [InlineData("claude-sonnet-5-6", "extreme", 30, "2", 2400, "Effort", "must be one of low, medium, high, xhigh, max")]
    [InlineData("claude-sonnet-5-6", "high", 0, "2", 2400, "MaxTurns", "must be at least 1")]
    [InlineData("claude-sonnet-5-6", "high", 30, "0", 2400, "MaxBudgetUsd", "must be above 0")]
    [InlineData("claude-sonnet-5-6", "high", 30, "1000.000001", 2400, "MaxBudgetUsd", "must be at most 1000")]
    [InlineData("claude-sonnet-5-6", "high", 30, "2", 0, "TimeoutSeconds", "must be at least 1")]
    [InlineData("claude-sonnet-5-6", "high", 30, "2", 86_401, "TimeoutSeconds", "must be at most 86400")]
    public void The_file_rule_names_each_broken_value(
        string model, string effort, int turns, string budgetUsd, int seconds, string key, string rule)
    {
        var values = new RoleValues(
            Model: model, Effort: effort, MaxTurns: turns, MaxBudgetUsd: Usd(budgetUsd), TimeoutSeconds: seconds);

        var broken = RoleValueChecks.BrokenBy(values);

        Assert.Equal([new BrokenValue(Key: key, Rule: rule)], broken);
    }

    [Fact]
    public void Values_at_the_ceilings_pass()
    {
        var values = Writer with { MaxBudgetUsd = 1000, TimeoutSeconds = 86_400 };

        Assert.Empty(RoleValueChecks.BrokenBy(values));
        Assert.Empty(RoleValueChecks.BrokenByRow(values, values.Model));
    }

    [Fact]
    public void A_row_takes_an_offered_model_or_the_model_of_the_file()
    {
        var offered = Writer with { Model = "claude-haiku-5-5" };
        var ofTheFile = Writer with { Model = "claude-custom-1" };
        var unknown = Writer with { Model = "made-up" };
        var refused = new BrokenValue(Key: "Model", Rule: "must be one of the offered models");

        Assert.Empty(RoleValueChecks.BrokenByRow(offered, Writer.Model));
        Assert.Empty(RoleValueChecks.BrokenByRow(ofTheFile, ofTheFile.Model));
        Assert.Equal([refused], RoleValueChecks.BrokenByRow(unknown, Writer.Model));
        Assert.Empty(RoleValueChecks.BrokenBy(unknown));
    }

    [Fact]
    public void A_row_takes_at_most_six_decimals()
    {
        var six = Writer with { MaxBudgetUsd = 1.123456m };
        var seven = Writer with { MaxBudgetUsd = 1.1234567m };
        var refused = new BrokenValue(Key: "MaxBudgetUsd", Rule: "must have at most 6 decimals");

        Assert.Empty(RoleValueChecks.BrokenByRow(six, Writer.Model));
        Assert.Equal([refused], RoleValueChecks.BrokenByRow(seven, Writer.Model));
        Assert.Empty(RoleValueChecks.BrokenBy(seven));
    }

    private static decimal Usd(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);
}
