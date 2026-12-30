using System.Runtime.Versioning;

namespace Cade.Tests.Journeys;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class NightJourneyTests
{
    private const string OpenGate = """{ "defaultCategory": "change", "selfStart": "open" }""";
    private const string Title = "Update the readme file";

    // The poller takes issues oldest first, so once the chore has a task the filed issue would have one too.
    [Fact]
    public async Task A_night_files_an_issue_from_a_finding()
    {
        var night = JourneyFixture.NightIn(TimeSpan.FromHours(-1));
        await using var journey = await JourneyFixture.StartAsync(new ScriptedSandboxRuntime("success"), night, OpenGate);
        var filed = await journey.WaitForItemAsync(item => item.Title == "Fix the readme command", "The filed issue");
        await WaitForNightAsync(journey, "done");
        var chore = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");
        await journey.WaitForStateAsync(chore, "delivered");

        Assert.Equal(["agent:proposed"], filed.Labels);
        Assert.Equal([JourneyFixture.SlugOf(chore)], await journey.Pipeline.Strings("select slug from tasks"));
        Assert.Equal(["file", "reject"], await journey.Pipeline.Strings("select verdict from findings order by id"));
        Assert.Equal("triaged, runs 2", await ProgressAsync(journey));
    }

    [Fact]
    public async Task A_sweep_out_of_turns_fails_the_night_and_not_the_day()
    {
        var agent = new ScriptedSandboxRuntime("success") { SweepRunsOutOfTurns = true };
        var night = JourneyFixture.NightIn(TimeSpan.FromHours(-1));
        await using var journey = await JourneyFixture.StartAsync(agent, night, OpenGate);
        await WaitForNightAsync(journey, "failed");
        var chore = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");
        await journey.WaitForStateAsync(chore, "delivered");

        Assert.Contains("error_max_turns", await journey.Pipeline.Scalar<string>("select reason from jobs"));
        Assert.Equal(1, await journey.Pipeline.Scalar<int>("select runs_started from jobs"));
    }

    // The scripted sweep costs exactly the budget of the night.
    [Fact]
    public async Task A_night_keeps_its_window_and_its_budget()
    {
        var night = JourneyFixture.NightIn(TimeSpan.FromHours(2));
        night.MaxCostUsdPerNight = 0.01m;
        await using var journey = await JourneyFixture.StartAsync(new ScriptedSandboxRuntime("success"), night, OpenGate);
        var chore = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");
        await journey.WaitForStateAsync(chore, "delivered");
        Assert.Equal(0, await journey.Pipeline.Scalar<int>("select count(*) from jobs"));

        journey.Clock.Advance(TimeSpan.FromMinutes(125));
        await WaitForNightAsync(journey, "cap_reached");
        Assert.Contains(
            "MaxCostUsdPerNight was reached before the triage, 0.01 USD of 0.01 USD",
            await journey.Pipeline.Scalar<string>("select reason from jobs"));
        Assert.Equal("swept, runs 1", await ProgressAsync(journey));
        Assert.Equal(
            0, await journey.Pipeline.Scalar<int>("select count(*) from outbox_actions where type = 'create_issue'"));
    }

    private static Task WaitForNightAsync(JourneyFixture journey, string outcome) =>
        journey.WaitUntilAsync(
            async () => await journey.Pipeline.Scalar<string>("select outcome from jobs") == outcome,
            $"The night that ends with {outcome}");

    private static Task<string?> ProgressAsync(JourneyFixture journey) =>
        journey.Pipeline.Scalar<string>("select concat(progress, ', runs ', runs_started) from jobs");
}
