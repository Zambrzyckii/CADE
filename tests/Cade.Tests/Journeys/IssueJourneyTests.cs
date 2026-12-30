using System.Runtime.Versioning;

namespace Cade.Tests.Journeys;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class IssueJourneyTests
{
    private const string Title = "Update the readme file";

    [Fact]
    public async Task An_answer_continues_the_same_task()
    {
        var agent = new ScriptedSandboxRuntime("question").Then("success");
        await using var journey = await JourneyFixture.StartAsync(agent);
        var issue = journey.GitHub.OpenIssue(Title, RunScenario.ValidTask, "agent");

        await journey.WaitForStateAsync(issue, "awaiting_answer");
        await journey.WaitForGitHubAsync(
            gitHub => gitHub.Item(issue).Comments.Exists(comment => comment.Body.Contains("Which database should the report read from?")),
            "The question on the issue");
        journey.OwnerComments(issue, "The second one.");
        await journey.WaitForStateAsync(issue, "delivered");

        Assert.Equal(2, await journey.Pipeline.Scalar<int>("select attempt from tasks"));
        Assert.Contains("The second one.", string.Join(' ', agent.StartedSpecs[1].Command.Arguments));
        await journey.WaitForGitHubAsync(gitHub => gitHub.Items.Any(item => item.IsPullRequest), "The pull request");
        Assert.Single(journey.GitHub.Items, item => item.IsPullRequest);
    }
}
