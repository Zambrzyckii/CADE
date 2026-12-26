using Cade.Domain.Runs;

namespace Cade.Tests.Domain.Runs;

public sealed class RunOutcomesTests
{
    [Theory]
    [InlineData(RunOutcome.Committed, true)]
    [InlineData(RunOutcome.NoChanges, true)]
    [InlineData(RunOutcome.AgentFailed, false)]
    [InlineData(RunOutcome.TimedOut, false)]
    [InlineData(RunOutcome.OrchestratorError, false)]
    [InlineData(RunOutcome.SecretDetected, false)]
    [InlineData(RunOutcome.Cancelled, false)]
    [InlineData(RunOutcome.Reviewed, true)]
    public void Success_and_retention_are_opposite(RunOutcome outcome, bool success)
    {
        Assert.Equal(success, outcome.IsSuccess);
        Assert.Equal(!success, outcome.ArchivesWorkspace);
    }

    [Theory]
    [InlineData(RunOutcome.Committed, true)]
    [InlineData(RunOutcome.NoChanges, false)]
    [InlineData(RunOutcome.AgentFailed, false)]
    [InlineData(RunOutcome.TimedOut, false)]
    [InlineData(RunOutcome.OrchestratorError, false)]
    [InlineData(RunOutcome.SecretDetected, false)]
    [InlineData(RunOutcome.Cancelled, false)]
    [InlineData(RunOutcome.Reviewed, false)]
    public void Only_a_committed_run_keeps_its_git_directory(RunOutcome outcome, bool keeps) =>
        Assert.Equal(keeps, outcome.KeepsGitDirectory);
}
