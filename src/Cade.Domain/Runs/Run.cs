using Cade.Domain.Agents;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Runs.Record;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Domain.Runs;

public sealed class Run
{
    private readonly List<string> _errors = [];

    private Run(
        RunId id, RunKind kind, TaskSpec task, RepositoryId repository, BranchName baseBranch, DateTimeOffset startedAt,
        JobKey? job, int? attempt)
    {
        Id = id;
        Kind = kind;
        Spec = task;
        Repository = repository;
        BaseBranch = baseBranch;
        Branch = AgentBranch.For(task.Id);
        StartedAt = startedAt;
        Job = job;
        Attempt = attempt;
    }

    public RunId Id { get; }

    public RunKind Kind { get; }

    public TaskSpec Spec { get; }

    public RepositoryId Repository { get; }

    public BranchName BaseBranch { get; }

    public AgentBranch Branch { get; }

    public DateTimeOffset StartedAt { get; }

    public JobKey? Job { get; }

    public int? Attempt { get; }

    public Workspace? Workspace { get; private set; }

    public AgentTelemetry? Telemetry { get; private set; }

    public CommitId? Commit { get; private set; }

    public RunOutcome? Outcome { get; private set; }

    public AgentDocumentOutcome? Document { get; private set; }

    public IReadOnlyList<string> Errors => _errors;

    public RunIdentity Identity =>
        new(
            Run: Id,
            Task: Spec.Id,
            Repository: Repository,
            BaseBranch: BaseBranch,
            BaseCommit: Workspace?.BaseCommit,
            Kind: Kind,
            Job: Job,
            Attempt: Attempt);

    public static Run Start(
        RunKind kind, TaskSpec task, RepositoryId repository, BranchName baseBranch, DateTimeOffset startedAt,
        int sequence = 1, JobKey? job = null, int? attempt = null)
    {
        EnsureOwner(kind, job);
        return new Run(
            id: RunId.For(task.Id, startedAt, RoleOf(kind), sequence), kind: kind, task: task, repository: repository,
            baseBranch: baseBranch, startedAt: startedAt, job: job, attempt: attempt);
    }

    public void AttachWorkspace(Workspace workspace) => Workspace = Once(Workspace, workspace, "workspace");

    public void RecordTelemetry(AgentTelemetry agent) => Telemetry = Once(Telemetry, agent, "agent result");

    public void RecordCommit(CommitId commit) => Commit = Once(Commit, commit, "commit");

    public void RecordDocument(AgentDocumentOutcome document) =>
        Document = Document is null ? document : throw AlreadyRecorded("document");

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

    private static void EnsureOwner(RunKind kind, JobKey? job)
    {
        if (kind.IsOwnedByJob && job is null)
        {
            throw new ArgumentOutOfRangeException(nameof(job), job, "A sweep or a triage run needs a job.");
        }

        if (!kind.IsOwnedByJob && job is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(job), job, "Only a sweep or a triage run has a job.");
        }
    }

    private static RunRole RoleOf(RunKind kind) => kind switch
    {
        RunKind.Implement => RunRole.Implement,
        RunKind.Review => RunRole.Review,
        RunKind.Fix => RunRole.Fix,
        RunKind.Plan => RunRole.Plan,
        RunKind.Sweep => RunRole.Sweep,
        RunKind.Triage => RunRole.Triage,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind."),
    };

    private static T Once<T>(T? current, T value, string fact)
        where T : class =>
        current is null ? value : throw AlreadyRecorded(fact);

    private static InvalidOperationException AlreadyRecorded(string fact) =>
        new($"The {fact} of the run was already recorded.");
}
