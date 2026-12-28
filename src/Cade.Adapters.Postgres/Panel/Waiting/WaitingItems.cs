using Cade.Adapters.Postgres.Panel.Tasks;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Panel;
using Cade.Application.Ports.Runs;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks.Lifecycle;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Waiting;

internal static class WaitingItems
{
    internal static async Task<IReadOnlyList<WaitingItem>> ToItemsAsync(
        WaitingRead read, IRunEvidenceStore evidence, CancellationToken ct)
    {
        var items = new List<WaitingItem>();
        foreach (var row in read.Tasks)
        {
            items.Add(await ToWaitingTaskAsync(row, read, evidence, ct));
        }

        items.AddRange(read.Findings.Select(ToWaitingFinding));
        return [.. items.OrderBy(item => item.Since)];
    }

    internal static OpenMergeDecision ToMergeDecision(MergeSelectRow row) => new(
        Category: row.Category,
        Proposal: row.Proposal is { } proposal
            ? Word<MergeRecommendation>(
                MergeRecommendationNames.TryParse, table: DecisionsTable, key: TaskSql.KeyOf(row.TaskId), column: "proposal",
                value: proposal)
            : null,
        ProposedAt: row.ProposedAt is { } proposed ? TaskSql.ToUtc(proposed) : null,
        ReviewReasons: row is { ProposalRunId: { } run, Verdict: { } verdict }
            ? RunEvidenceCodec.ReadVerdict(run: run, json: verdict).Reasons
            : [],
        ReviewedHead: row.ReviewedSha);

    private static async Task<WaitingItem> ToWaitingTaskAsync(
        TaskSelectRow row, WaitingRead read, IRunEvidenceStore evidence, CancellationToken ct)
    {
        var task = TaskRowSql.ToTask(row);
        var since = TaskSql.ToUtc(row.StateSince);
        return task.State switch
        {
            TaskState.AwaitingAnswer => new WaitingItem.Question(
                since, task, read.Questions.TryGetValue(row.Id, out var question) ? ToQuestion(question) : null),
            TaskState.NeedsHuman => await ToFailureAsync(evidence, since, task, ct),
            TaskState.Delivered => new WaitingItem.Merge(
                since, task, read.Merges.TryGetValue(row.Id, out var merge) ? ToMergeDecision(merge) : null),
            TaskState.AwaitingDecision => read.Splits.TryGetValue(row.Id, out var split)
                ? new WaitingItem.Split(since, task, ToChildren(task, split))
                : new WaitingItem.HeldChange(since, task),
            _ => throw new InvalidOperationException($"A task in the state {task.State.Name} does not wait for the owner."),
        };
    }

    private static WaitingItem.Finding ToWaitingFinding(WaitingFindingSelectRow row)
    {
        var key = new FindingKey(row.Id);
        return new WaitingItem.Finding(
            Since: row.ProposedAt is { } proposed
                ? TaskSql.ToUtc(proposed)
                : throw new StoredDataException(
                    table: DecisionsTable, key: key.ToString(), reason: "its open filing has no proposed_at"),
            Key: key,
            Repository: Stored(
                table: FindingsTable, key: key.ToString(), column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Text: row.Text,
            Path: row.Path,
            Evidence: row.Evidence,
            Category: row.Category,
            TriageReason: row.VerdictReason,
            Issue: row.Issue is { } issue ? new IssueNumber(issue) : null);
    }

    private static AskedQuestion ToQuestion(QuestionSelectRow row) => new(
        AskedBy: Word<RunKind>(RunKindNames.TryParse, table: RunsTable, key: row.Id, column: "kind", value: row.Kind),
        Text: row.Question,
        AskedAt: StoredTime(run: row.Id, member: "askedAt", text: row.AskedAt)
            ?? throw new StoredDataException(table: RunsTable, key: row.Id, reason: "its question has no askedAt"));

    private static async Task<WaitingItem> ToFailureAsync(
        IRunEvidenceStore evidence, DateTimeOffset since, TaskRow task, CancellationToken ct)
    {
        var attempt = await evidence.ReadAttemptAsync(task.Key, task.Attempt, ct);
        return new WaitingItem.Failure(
            since, task, attempt.Verification?.Failures ?? [], attempt.Verdict?.Reasons ?? []);
    }

    private static IReadOnlyList<SplitChild> ToChildren(TaskRow task, SplitSelectRow row)
    {
        var run = row.ProposalRunId ?? throw new StoredDataException(
            table: DecisionsTable, key: task.Id.Value, reason: "its open split names no plan run");
        return RunEvidenceCodec.ReadSplit(
            run: run,
            json: row.Payload ?? throw new StoredDataException(
                table: DecisionsTable, key: task.Id.Value, reason: "its open split has no payload")).Children;
    }
}
