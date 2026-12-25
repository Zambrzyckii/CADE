using Cade.Adapters.Local.WorkspaceGit;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Cade.Tests.Support;
using LibGit2Sharp;

namespace Cade.Tests.Application;

public sealed class PushBranchHandlerTests : IDisposable
{
    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");
    private static readonly SecretSet Secrets = new([]);

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempRepo _remote = TempRepo.Create(bare: true);
    private readonly TempDir _data = new();
    private readonly LibGit2WorkspaceGit _git;
    private readonly PushBranchHandler _handler;

    public PushBranchHandlerTests()
    {
        _git = new LibGit2WorkspaceGit(TestStorage.Under(_data.Path));
        _handler = new PushBranchHandler(_git, new FakeRepositoryHost(_remote.Path));
    }

    public void Dispose()
    {
        _data.Dispose();
        _remote.Dispose();
        _source.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OutboxAction ActionFor(
        WorkspaceLocation location, Workspace workspace, CommitId commit, PushMode mode = PushMode.Force) => new(
        Id: 1, TaskKey: new TaskKey(1), Attempt: 1, Seq: 1, Type: OutboxActionType.PushBranch,
        IdempotencyKey: "task/1/attempt/1/push_branch",
        Payload: new PushBranchPayload(
            Repository: Repository,
            Workspace: location,
            Branch: workspace.Branch,
            BaseCommit: workspace.BaseCommit,
            Commit: commit,
            Mode: mode),
        Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null);

    private (Workspace Workspace, CommitId Commit) CommittedWorkspace()
    {
        var workspace = TestStorage.CreateWorkspace(_data.Path, _source.Path);
        File.WriteAllText(Path.Combine(workspace.Location.Value, "a.txt"), "changed");
        var commit = _git.CommitChanges(
            workspace, TaskTitle.Parse("Add first file"), new CommitAuthor("Owner", "owner@example.invalid"),
            DateTimeOffset.UnixEpoch);
        return (workspace, commit ?? throw new InvalidOperationException("Nothing was committed."));
    }

    [Fact]
    public async Task Push_action_pushes_the_payload_commit()
    {
        var (workspace, commit) = CommittedWorkspace();

        var result = await _handler.ExecuteAsync(ActionFor(workspace.Location, workspace, commit), Secrets, Ct);

        Assert.Equal(new OutboxResult.Done(), result);
        using var remote = new Repository(_remote.Path);
        Assert.Equal(commit.Value, remote.Refs["refs/heads/agent/t1"].TargetIdentifier);
    }

    [Fact]
    public async Task Workspace_outside_the_data_root_is_refused()
    {
        var (workspace, commit) = CommittedWorkspace();
        using var elsewhere = new TempDir();
        var action = ActionFor(WorkspaceLocation.Parse(elsewhere.Path), workspace, commit);

        await Assert.ThrowsAsync<UntrustedWorkspaceException>(() => _handler.ExecuteAsync(action, Secrets, Ct));

        using var remote = new Repository(_remote.Path);
        Assert.Null(remote.Refs["refs/heads/agent/t1"]);
    }

    [Fact]
    public async Task Refused_fast_forward_fails_without_a_retry()
    {
        var (workspace, commit) = CommittedWorkspace();
        var owner = _source.CommitToBranch("agent/t1", "owner.txt", "owner", "Owner work", from: workspace.BaseCommit.Value);
        using (var source = new Repository(_source.Path))
        {
            source.Network.Push(source.Network.Remotes.Add("target", _remote.Path), "refs/heads/agent/t1:refs/heads/agent/t1");
        }

        var refused = await Assert.ThrowsAsync<PushRejectedException>(
            () => _handler.ExecuteAsync(
                ActionFor(workspace.Location, workspace, commit, mode: PushMode.FastForward), Secrets, Ct));

        Assert.Equal($"agent/t1 is not a fast-forward of {owner}", refused.Message);
        using var remote = new Repository(_remote.Path);
        Assert.Equal(owner, remote.Refs["refs/heads/agent/t1"].TargetIdentifier);
    }

    [Fact]
    public async Task Refused_force_push_fails_with_the_push_rejection()
    {
        var (workspace, commit) = CommittedWorkspace();
        var lockFile = Path.Combine(_remote.Path, "refs", "heads", "agent", "t1.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");

        await Assert.ThrowsAsync<PushRejectedException>(
            () => _handler.ExecuteAsync(ActionFor(workspace.Location, workspace, commit), Secrets, Ct));
    }
}
