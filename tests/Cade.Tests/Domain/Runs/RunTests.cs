using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Tests.Domain.Runs;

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
    public void Facts_are_recorded_once(string fact)
    {
        var run = SampleRun.NewRun();
        Action record = fact switch
        {
            "workspace" => () => run.AttachWorkspace(SampleRun.Workspace()),
            "agent" => () => run.RecordTelemetry(SampleRun.Agent()),
            "commit" => () => run.RecordCommit(CommitId.Parse(SampleRun.BaseCommit)),
            _ => throw new ArgumentOutOfRangeException(nameof(fact)),
        };
        record();

        Assert.Throws<InvalidOperationException>(record);
    }
}
