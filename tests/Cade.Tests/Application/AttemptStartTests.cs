using Cade.Application.Delivery;
using Cade.Application.Queue;
using Cade.Domain.Repositories;

namespace Cade.Tests.Application;

public sealed class AttemptStartTests
{
    private static readonly CommitId Pushed = CommitId.Parse("0123456789abcdef0123456789abcdef01234567");

    private static PullRequestLink Link(PullRequestState state) => new(new PullRequestNumber(7), state);

    [Fact]
    public void Open_pull_request_is_continued()
    {
        var start = AttemptStart.For(Link(PullRequestState.Open), Pushed, "Shorter please", retriedAfterFinish: false);

        Assert.Equal(new AttemptStart.ContinuePullRequest(new PullRequestNumber(7), Pushed, "Shorter please"), start);
    }

    [Fact]
    public void Merged_pull_request_is_refused()
    {
        var start = AttemptStart.For(Link(PullRequestState.Merged), Pushed, null, retriedAfterFinish: true);

        Assert.Equal(new AttemptStart.Refused("pull request #7 was merged before CADE continued it"), start);
    }

    [Fact]
    public void Closed_pull_request_without_retry_is_refused()
    {
        var start = AttemptStart.For(Link(PullRequestState.Closed), Pushed, null, retriedAfterFinish: false);

        Assert.Equal(new AttemptStart.Refused("pull request #7 was closed before CADE continued it"), start);
    }

    [Fact]
    public void Closed_pull_request_after_retry_starts_fresh()
    {
        var start = AttemptStart.For(Link(PullRequestState.Closed), Pushed, "Start again with tests.", retriedAfterFinish: true);

        Assert.IsType<AttemptStart.Fresh>(start);
    }

    [Fact]
    public void No_pull_request_starts_fresh()
    {
        var start = AttemptStart.For(link: null, lastPushed: null, request: null, retriedAfterFinish: false);

        Assert.IsType<AttemptStart.Fresh>(start);
    }
}
