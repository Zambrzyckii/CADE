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

    private static Task WaitForNightAsync(JourneyFixture journey, string outcome) =>
        journey.WaitUntilAsync(
            async () => await journey.Pipeline.Scalar<string>("select outcome from jobs") == outcome,
            $"The night that ends with {outcome}");

    private static Task<string?> ProgressAsync(JourneyFixture journey) =>
        journey.Pipeline.Scalar<string>("select concat(progress, ', runs ', runs_started) from jobs");
}
