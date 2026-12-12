using Cade.Domain.Agents;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Domain.Runs;

public sealed class Run
{
    private readonly List<string> _errors = [];

    private Run(RunId id, RunKind kind, TaskSpec task, RepositoryId repository, BranchName baseBranch, DateTimeOffset startedAt)
    {
        Id = id;
        Kind = kind;
        Task = task;
        Repository = repository;
        BaseBranch = baseBranch;
        Branch = AgentBranch.For(task.Id);
        StartedAt = startedAt;
    }

    public RunId Id { get; }

    public RunKind Kind { get; }

    public TaskSpec Task { get; }

    public RepositoryId Repository { get; }

    public BranchName BaseBranch { get; }

    public AgentBranch Branch { get; }

    public DateTimeOffset StartedAt { get; }

    public Workspace? Workspace { get; private set; }

    public AgentTelemetry? Agent { get; private set; }

    public CommitId? Commit { get; private set; }

    public Uri? PullRequest { get; private set; }

    public RunOutcome? Outcome { get; private set; }

    public IReadOnlyList<string> Errors => _errors;

    public RunIdentity Identity => new(Id, Task.Id, Repository, BaseBranch, Workspace?.BaseCommit, Kind);

    public static Run Start(
        RunKind kind, TaskSpec task, RepositoryId repository, BranchName baseBranch, DateTimeOffset startedAt) =>
        new(RunId.For(task.Id, startedAt), kind, task, repository, baseBranch, startedAt);

    public void AttachWorkspace(Workspace workspace) => Workspace = Once(Workspace, workspace, "workspace");

    public void RecordAgent(AgentTelemetry agent) => Agent = Once(Agent, agent, "agent result");

    public void RecordCommit(CommitId commit) => Commit = Once(Commit, commit, "commit");

    public void RecordPullRequest(Uri pullRequest) => PullRequest = Once(PullRequest, pullRequest, "pull request");

    public void Finish(RunOutcome outcome, string? error = null)
    {
        if (Outcome is not null)
        {
            throw AlreadyRecorded("outcome");
        }

        Outcome = outcome;
        if (error is not null)
        {
            AddError(error);
        }
    }

    public void AddError(string error) => _errors.Add(error);

    private static T Once<T>(T? current, T value, string fact)
        where T : class =>
        current is null ? value : throw AlreadyRecorded(fact);

    private static InvalidOperationException AlreadyRecorded(string fact) =>
        new($"The {fact} of the run was already recorded.");
}
