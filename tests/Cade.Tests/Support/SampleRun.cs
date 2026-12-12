using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Support;

internal static class SampleRun
{
    public const string BaseCommit = "b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1";

    public static RunIdentity Identity() => new(
        RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero)),
        TaskId.Parse("t1"),
        RepositoryId.Parse("acme/widgets"),
        BranchName.Parse("main"),
        CommitId.Parse(BaseCommit));

    public static RunProvenance Provenance() => new(
        new HarnessVersion(new TreeVersion("a1", WorkingTreeState.Dirty), new TreeVersion("h1", WorkingTreeState.Clean)),
        "sha256:abc",
        "docker",
        new AgentVersion("Claude Code", "2.1.340"),
        "claude-sonnet-5-5");

    public static AgentTelemetry Agent() => new(
        new SessionStarted("s1", "claude-sonnet-5-5", "2.1.340"),
        new SessionFinished("s1", "success", false, 7, 0.12m, 95000, null),
        5,
        0,
        Termination.Exited);

    public static RunResult Result(RunOutcome outcome = RunOutcome.PullRequestOpened, params string[] errors) => new(
        outcome,
        new Uri("https://github.com/acme/widgets/pull/1"),
        errors,
        new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero),
        TimeSpan.FromSeconds(95));

    public static RunRecord Record(RunOutcome outcome = RunOutcome.PullRequestOpened, params string[] errors) =>
        new(Identity(), Provenance(), Agent(), Result(outcome, errors));
}
