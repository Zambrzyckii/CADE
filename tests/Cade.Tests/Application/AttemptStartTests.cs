using Cade.Application.Queue;
using Cade.Domain.Repositories;

namespace Cade.Tests.Application;

public sealed class AttemptStartTests
{
    private static readonly CommitId Pushed = CommitId.Parse("0123456789abcdef0123456789abcdef01234567");

    [Fact]
    public void Open_pull_request_is_continued()
    {
        var start = AttemptStart.For(7, Pushed, "Shorter please", PullRequestState.Open, retriedAfterFinish: false);

        Assert.Equal(new AttemptStart.ContinuePullRequest(new PullRequestNumber(7), Pushed, "Shorter please"), start);
    }

    [Fact]
    public void Merged_pull_request_is_refused()
    {
        var start = AttemptStart.For(7, Pushed, null, PullRequestState.Merged, retriedAfterFinish: true);

        Assert.Equal(new AttemptStart.Refused("pull request #7 was merged before CADE continued it"), start);
    }

    [Fact]
    public void Closed_pull_request_without_retry_is_refused()
    {
        var start = AttemptStart.For(7, Pushed, null, PullRequestState.Closed, retriedAfterFinish: false);

        Assert.Equal(new AttemptStart.Refused("pull request #7 was closed before CADE continued it"), start);
    }

    [Fact]
    public void Closed_pull_request_after_retry_starts_fresh()
    {
        var start = AttemptStart.For(7, Pushed, "Start again with tests.", PullRequestState.Closed, retriedAfterFinish: true);

        Assert.IsType<AttemptStart.Fresh>(start);
    }

    [Fact]
    public void No_pull_request_starts_fresh()
    {
        var start = AttemptStart.For(number: null, lastPushed: null, request: null, state: null, retriedAfterFinish: false);

        Assert.IsType<AttemptStart.Fresh>(start);
    }
}
