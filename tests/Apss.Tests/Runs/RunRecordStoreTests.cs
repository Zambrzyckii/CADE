using Apss.Worker.Runs;

namespace Apss.Tests.Runs;

public sealed class RunRecordStoreTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    internal static RunRecord Sample(RunOutcome outcome = RunOutcome.PullRequestOpened) => new(
        RunId: "t1-20261210080910", TaskId: "t1", Repo: "acme/widgets", BaseBranch: "main", BaseCommit: "b1",
        RepoCommit: "a1", RepoDirty: true, HarnessTree: "h1", HarnessDirty: false,
        ClaudeVersion: "2.1.340", Model: "claude-sonnet-5-5", ImageId: "sha256:abc", Runtime: "docker",
        SessionId: "s1", Subtype: "success", IsError: false, NumTurns: 7, TotalCostUsd: 0.12m, ToolCalls: 5,
        ExitCode: 0, StartedAt: new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero),
        Duration: TimeSpan.FromSeconds(95), Outcome: outcome,
        PullRequest: new Uri("https://github.com/acme/widgets/pull/1"), Error: null);

    [Fact]
    public void Record_round_trips()
    {
        var record = Sample();

        var path = RunRecordStore.Write(Path.Combine(_dir.Path, "run"), record);

        Assert.Equal(Path.Combine(_dir.Path, "run", "record.json"), path);
        Assert.Equal(record, RunRecordStore.Read(path));
    }

    [Fact]
    public void Outcome_is_written_as_a_string()
    {
        var path = RunRecordStore.Write(_dir.Path, Sample(RunOutcome.NoChanges));

        Assert.Contains("\"outcome\": \"NoChanges\"", File.ReadAllText(path));
    }
}
