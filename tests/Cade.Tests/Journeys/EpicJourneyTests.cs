using System.Runtime.Versioning;
using Cade.Application.Tasks.Stages;

namespace Cade.Tests.Journeys;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class EpicJourneyTests
{
    private const string Title = "Greet the reader";
    private const string Body = "## Goal\nGreet the reader.\n\n## Acceptance criteria\n- Two greetings.\n\n## Kind\nepic\n";

    // The second child needs another change than the first, which its branch already holds.
    [Fact]
    public async Task An_approved_epic_becomes_two_merged_pull_requests()
    {
        var agent = new ScriptedSandboxRuntime("success").Then("two-files");
        await using var journey = await JourneyFixture.StartAsync(agent);
        var epic = journey.GitHub.OpenIssue(Title, Body, "agent");
        await journey.WaitForStateAsync(epic, "awaiting_decision");
        await journey.WaitForCommentAsync(epic, "CADE proposes to split this epic into 2 issues.");
        journey.OwnerComments(epic, "/approve");

        var greeting = await journey.WaitForItemAsync(
            item => item.Title == "Add a greeting line to the readme", "The first child");
        var farewell = await journey.WaitForItemAsync(
            item => item.Title == "Add a farewell line to the readme", "The second child");
        Assert.Contains("agent", greeting.Labels);
        Assert.Contains("agent", farewell.Labels);
        Assert.Contains($"## Depends on\n\n- #{greeting.Number}", farewell.Body);

        await journey.WaitForStateAsync(greeting.Number, "delivered");
        await journey.WaitForStateAsync(farewell.Number, "queued");
        journey.GitHub.Merge((await journey.WaitForPullRequestAsync(greeting.Number)).Number);
        var mainWithGreeting = journey.Pipeline.Scenario.Remote.BranchTip("main");
        await journey.WaitForStateAsync(farewell.Number, "delivered");
        journey.GitHub.Merge((await journey.WaitForPullRequestAsync(farewell.Number)).Number);

        await journey.WaitForItemAsync(item => item.Number == epic && !item.IsOpen, "The closed epic");
        await journey.WaitForCommentAsync(
            epic, $"Every issue of this epic is merged, #{greeting.Number} and #{farewell.Number}.");
        Assert.Equal("split approved", await journey.ReasonOfAsync(epic));
        Assert.Equal(
            mainWithGreeting,
            await journey.Pipeline.Scalar<string>(
                "select base_commit from runs where kind = 'implement' order by started_at desc limit 1"));
        Assert.Equal(
            ["merged_as_is", "merged_as_is"],
            await journey.Pipeline.Strings("select decision from decisions where action = 'merge' order by id"));
    }

    [Fact]
    public async Task A_split_rejected_twice_needs_a_human()
    {
        var agent = new ScriptedSandboxRuntime("success");
        await using var journey = await JourneyFixture.StartAsync(agent);
        var epic = journey.GitHub.OpenIssue(Title, Body, "agent");
        await journey.WaitForStateAsync(epic, "awaiting_decision");
        journey.OwnerComments(epic, "/reject the split is too fine");
        await journey.WaitUntilAsync(
            async () => await journey.Pipeline.Scalar<int>(
                "select count(*) from tasks where status = 'awaiting_decision' and attempt = 2") == 1,
            "The second split");
        journey.OwnerComments(epic, "/reject still too fine");
        await journey.WaitForStateAsync(epic, "needs_human");
        await journey.WaitForCommentAsync(epic, PlanTransitions.RejectedTwice);
        await journey.WaitForLabelAsync(epic, "agent:awaiting-owner");

        Assert.Equal(PlanTransitions.RejectedTwice, await journey.ReasonOfAsync(epic));
        Assert.Equal(2, agent.StartedSpecs.Count);
        Assert.Contains("the split is too fine", agent.StartedSpecs[1].Command.Arguments[2]);
    }
}
