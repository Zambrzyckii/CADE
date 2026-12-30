using System.Runtime.Versioning;

namespace Cade.EndToEnd;

[Trait("Category", "Docker")]
[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class WorkerProgramTests
{
    // Explicit, because the worker of this test would remove the sandboxes of Docker tests that run beside it.
    [Fact(Explicit = true)]
    public async Task An_issue_becomes_a_merged_pull_request()
    {
        await using var fixture = await ProgramFixture.CreateAsync();
        fixture.GitHub.OpenIssue("Update the readme file", RunScenario.ValidTask, "agent");
        fixture.StartWorker();

        var isDelivered = (StandInItem item) => item.IsPullRequest && item.Labels.Contains("agent:awaiting-owner");
        var pullRequest = await fixture.WaitForItemAsync(isDelivered, "The pull request", TimeSpan.FromSeconds(90));
        var branch = pullRequest.Branches!.Head;
        Assert.Equal("agent/sample-issue-1", branch);
        Assert.Equal($"changed by the fake agent on {branch}\n", fixture.FileOn(branch, "fake-change.txt"));
        Assert.Equal(
            ["implement committed true", "review reviewed"],
            await fixture.StringsAsync(
                "select concat_ws(' ', kind, outcome, result->'verification'->>'passed') from runs order by kind"));

        fixture.GitHub.Merge(pullRequest.Number);
        await fixture.WaitForRowAsync(
            "select decision from decisions where action = 'merge'", "merged_as_is", TimeSpan.FromSeconds(30));

        Assert.Equal(0, await fixture.StopWorkerAsync());
        Assert.Empty(await SandboxLeftovers.FindAsync(TestContext.Current.CancellationToken));
        Assert.Empty(fixture.UnansweredRequests);
        Assert.Empty(fixture.LoggedErrors);
    }
}
