using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Tests.Domain;

public sealed class RunTests
{
    [Fact]
    public void Outcome_is_set_once()
    {
        var run = SampleRun.NewRun();
        run.Finish(RunOutcome.NoChanges);

        Assert.Throws<InvalidOperationException>(() => run.Finish(RunOutcome.AgentFailed));

        Assert.Equal(RunOutcome.NoChanges, run.Outcome);
    }

    [Theory]
    [InlineData("workspace")]
    [InlineData("agent")]
    [InlineData("commit")]
    [InlineData("pull request")]
    public void Facts_are_recorded_once(string fact)
    {
        var run = SampleRun.NewRun();
        Action record = fact switch
        {
            "workspace" => () => run.AttachWorkspace(SampleRun.Workspace()),
            "agent" => () => run.RecordAgent(SampleRun.Agent()),
            "commit" => () => run.RecordCommit(CommitId.Parse(SampleRun.BaseCommit)),
            "pull request" => () => run.RecordPullRequest(new Uri("https://example.invalid/pr/1")),
            _ => throw new ArgumentOutOfRangeException(nameof(fact)),
        };
        record();

        Assert.Throws<InvalidOperationException>(record);
    }

    [Fact]
    public void Run_keeps_its_kind_in_the_identity()
    {
        var run = Run.Start(
            RunKind.Review, SampleRun.Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main"), DateTimeOffset.UnixEpoch);

        Assert.Equal(RunKind.Review, run.Identity.Kind);
    }

    [Fact]
    public void Errors_keep_their_order()
    {
        var run = SampleRun.NewRun();

        run.AddError("first");
        run.Finish(RunOutcome.OrchestratorError, "second");
        run.AddError("third");

        Assert.Equal(["first", "second", "third"], run.Errors);
    }

    [Fact]
    public void Identity_carries_the_base_commit_of_the_workspace()
    {
        var run = SampleRun.NewRun();
        Assert.Null(run.Identity.BaseCommit);

        run.AttachWorkspace(SampleRun.Workspace());

        Assert.Equal(CommitId.Parse(SampleRun.BaseCommit), run.Identity.BaseCommit);
        Assert.Equal(run.Id, run.Identity.Run);
        Assert.Equal(run.Task.Id, run.Identity.Task);
        Assert.Equal(run.Repository, run.Identity.Repository);
        Assert.Equal(run.BaseBranch, run.Identity.BaseBranch);
    }
}
