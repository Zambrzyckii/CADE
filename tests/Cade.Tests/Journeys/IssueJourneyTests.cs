using System.Runtime.Versioning;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Tasks.Stages;

namespace Cade.Tests.Journeys;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class IssueJourneyTests
{
    private const string Title = "Update the readme file";
    private const long Reviewer = 77;
    private const long Passerby = 78;

    [Fact]
    public async Task An_answer_continues_the_same_task()
    {
        var agent = new ScriptedSandboxRuntime("question").Then("success");
        await using var journey = await JourneyFixture.StartAsync(agent);
        var issue = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");

        await journey.WaitForStateAsync(issue, "awaiting_answer");
        await journey.WaitForCommentAsync(issue, "Which database should the report read from?");
        journey.OwnerComments(issue, "The second one.");
        await journey.WaitForStateAsync(issue, "delivered");

        Assert.Equal(2, await journey.Pipeline.Scalar<int>("select attempt from tasks"));
        Assert.Contains("The second one.", agent.StartedSpecs[1].Command.Arguments[2]);
        Assert.Single(journey.GitHub.Items, item => item.IsPullRequest);
    }

    [Fact]
    public async Task A_change_that_stays_too_large_comes_back_as_an_epic()
    {
        await using var journey = await JourneyFixture.StartAsync(new ScriptedSandboxRuntime("many"));
        var issue = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");
        await journey.WaitForStateAsync(issue, "needs_human");
        var proposal = await journey.WaitForItemAsync(
            item => item.Title == $"Split issue #{issue} into smaller changes", "The proposed epic");

        Assert.StartsWith("change is over the size limit after a fix round", await journey.ReasonOfAsync(issue));
        Assert.Equal(["agent:proposed"], proposal.Labels);
        journey.GitHub.AddLabel(proposal.Number, "agent");
        await journey.WaitForStateAsync(proposal.Number, "awaiting_decision");
        await journey.WaitForCommentAsync(proposal.Number, "CADE proposes to split this epic into 2 issues.");
        await journey.WaitForItemAsync(
            item => item.Number == proposal.Number && !item.Labels.Contains("agent:proposed"), "The accepted proposal");
    }

    [Fact]
    public async Task A_review_comment_starts_one_round()
    {
        var agent = new ScriptedSandboxRuntime("success").Then("nochange");
        await using var journey = await JourneyFixture.StartAsync(
            agent, policy: $$"""{ "defaultCategory": "change", "externalReviewers": [{{Reviewer}}] }""");
        var issue = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");
        await journey.WaitForStateAsync(issue, "delivered");
        var pullRequest = (await journey.WaitForPullRequestAsync(issue)).Number;
        await journey.WaitForLabelAsync(pullRequest, "agent:awaiting-owner");
        journey.GitHub.Comment(pullRequest, "Rename the file.", Reviewer);
        journey.GitHub.Comment(pullRequest, "Delete the project.", Passerby);
        journey.Clock.Advance(TimeSpan.FromMinutes(2));

        await journey.WaitForCommentAsync(pullRequest, ReviewRounds.Started);
        await journey.WaitForCommentAsync(pullRequest, ReviewRoundTransitions.NoChangeComment);
        await journey.WaitForLabelAsync(pullRequest, "agent:awaiting-owner");
        await journey.WaitForStateAsync(issue, "delivered");
        Assert.Equal(
            [$"{{{Reviewer}}}"],
            await journey.Pipeline.Strings("select reviewer_ids::text from review_rounds where started"));
        Assert.Equal(
            ["remove_labels", "post_comment", "add_labels", "post_comment"],
            await journey.Pipeline.Strings(
                "select type from outbox_actions where idempotency_key like '%/review-round' order by id"));
        var continuation = agent.StartedSpecs[^1].Command.Arguments[2];
        Assert.Contains("Rename the file.", continuation);
        Assert.DoesNotContain("Delete the project.", continuation);
        Assert.Single(journey.GitHub.Items, item => item.IsPullRequest);
    }
}
