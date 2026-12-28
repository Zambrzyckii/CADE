using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed class RecordingOutbox : IOutboxStore
{
    public List<PurposedOutboxAction> IssueActions { get; } = [];

    public List<TaskWrite> TaskWrites { get; } = [];

    public Task<int> EnqueueForIssueAsync(IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        IssueActions.AddRange(actions);
        return Task.FromResult(actions.Count);
    }

    public Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        TaskWrites.Add(new TaskWrite(task, attempt, expected, actions));
        return Task.FromResult<OutboxWriteResult>(new OutboxWriteResult.Written(actions.Count));
    }

    public Task<ItemWriteResult> EnqueueForItemAsync(
        RepositoryItemId item, PurposedOutboxAction action, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
        IReadOnlyList<string> keys, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct) =>
        throw new NotSupportedException();
}
