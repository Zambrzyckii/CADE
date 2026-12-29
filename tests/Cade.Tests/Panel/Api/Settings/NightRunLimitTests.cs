using Cade.Application.Agents.RoleSettings;
using Cade.Panel.Api.Settings;

namespace Cade.Tests.Panel.Api.Settings;

public sealed class NightRunLimitTests
{
    private const int Floor = 1800;

    [Fact]
    public void The_floor_holds_without_values()
    {
        var limit = NightRunLimit.Longest(floorSeconds: Floor, sweep: null, triage: null);

        Assert.Equal(TimeSpan.FromMinutes(30), limit);
    }

    [Fact]
    public void A_longer_time_limit_of_a_night_role_wins()
    {
        var sweep = TimeLimitOf(3600);

        var withLongerSweep = NightRunLimit.Longest(floorSeconds: Floor, sweep: sweep, triage: TimeLimitOf(1200));
        var withLongerTriage = NightRunLimit.Longest(floorSeconds: Floor, sweep: sweep, triage: TimeLimitOf(7200));

        Assert.Equal(TimeSpan.FromMinutes(60), withLongerSweep);
        Assert.Equal(TimeSpan.FromMinutes(120), withLongerTriage);
    }

    [Fact]
    public void A_shorter_time_limit_leaves_the_floor()
    {
        var limit = NightRunLimit.Longest(floorSeconds: Floor, sweep: TimeLimitOf(60), triage: TimeLimitOf(60));

        Assert.Equal(TimeSpan.FromMinutes(30), limit);
    }

    private static RoleValues TimeLimitOf(int seconds) =>
        new(Model: "claude-opus-5-6", Effort: "high", MaxTurns: 40, MaxBudgetUsd: 2, TimeoutSeconds: seconds);
}
