using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Tests.Application.Agents.RoleSettings;

public sealed class ValuesInForceTests
{
    private static readonly RoleValues FileValues = new(
        Model: "claude-sonnet-5-6", Effort: "high", MaxTurns: 30, MaxBudgetUsd: 2, TimeoutSeconds: 2400);

    [Fact]
    public void Without_a_row_the_file_holds()
    {
        var inForce = ValuesInForce.Between(FileValues, row: null);

        Assert.IsType<ValuesInForce.FromFile>(inForce);
        Assert.Equal(FileValues, inForce.Values);
    }

    [Fact]
    public void A_row_that_passes_the_rule_holds()
    {
        var values = new RoleValues(
            Model: "claude-opus-5-6", Effort: "max", MaxTurns: 12, MaxBudgetUsd: 1.5m, TimeoutSeconds: 900);
        var row = RowOf(values);

        var inForce = ValuesInForce.Between(FileValues, row);

        Assert.Same(row, Assert.IsType<ValuesInForce.FromRow>(inForce).Row);
        Assert.Equal(values, inForce.Values);
    }

    [Fact]
    public void A_row_that_breaks_the_rule_leaves_the_file()
    {
        var row = RowOf(FileValues with { MaxBudgetUsd = 5000 });

        var inForce = ValuesInForce.Between(FileValues, row);

        var refused = Assert.IsType<ValuesInForce.RowRefused>(inForce);
        Assert.Equal(FileValues, refused.Values);
        Assert.Same(row, refused.Row);
        Assert.Equal("MaxBudgetUsd", Assert.Single(refused.Broken).Key);
    }

    [Fact]
    public void A_row_with_the_model_of_the_file_holds()
    {
        var file = FileValues with { Model = "claude-custom-1" };
        var row = RowOf(file with { MaxTurns = 12 });

        var inForce = ValuesInForce.Between(file, row);

        Assert.IsType<ValuesInForce.FromRow>(inForce);
        Assert.Equal(row.Values, inForce.Values);
    }

    private static StoredRoleValues RowOf(RoleValues values) =>
        new(Id: 7, Role: AgentRole.Writer, Values: values, ChangedAt: DateTimeOffset.UnixEpoch);
}
