using Cade.Application.Outbox;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

public sealed class LabelRepairs(FailureReports failureReports, ILogger<IssuePoller> logger)
{
    internal static readonly OutboxPurpose ClearNeedsSpecPurpose = OutboxPurpose.For("clear-needs-spec");
    internal static readonly OutboxPurpose ClearProposedPurpose = OutboxPurpose.For("clear-proposed");

    // Compares the labels of the pass's list with the state each task had when the pass read the tasks. The pass reads the
    // labels before the tasks, so a repair can only follow the newer state, and EnqueueForTaskAsync checks the state again.
    public async Task WriteAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, IReadOnlyList<IssueSnapshot> listed, SecretSet loaded,
        CancellationToken ct)
    {
        var labelsOf = listed.ToDictionary(issue => issue.Number, issue => issue.Labels);
        foreach (var task in tasks.Where(task => task.State != TaskState.Closed && LabelRepair.Applies(task.State)))
        {
            if (!labelsOf.TryGetValue(task.Issue.Value, out var labels))
            {
                continue;
            }

            var actions = RepairsFor(repository, task, labels);
            if (actions.Count > 0)
            {
                await IssueGuard.RunAsync(
                    logger,
                    repository,
                    task.Issue.Value,
                    loaded,
                    () => failureReports.WriteTaskActionsAsync(task, task.State, actions, ct),
                    ct);
            }
        }
    }

    private static List<PurposedOutboxAction> RepairsFor(RepositoryId repository, IssueTask task, IReadOnlyList<string> labels)
    {
        var actions = new List<PurposedOutboxAction>();
        var target = IssueTarget.Issue(task.Issue.Value);
        // A task in needs_human waits for the owner once its failure report is written, and the report adds the label
        // itself, so before the report the label is neither restored nor cleared.
        switch (task.State, labels.Contains(AgentLabels.AwaitingOwner), task.FailureReported)
        {
            case (TaskState.AwaitingAnswer or TaskState.AwaitingDecision, false, _):
            case (TaskState.NeedsHuman, false, true):
                actions.Add(new PurposedOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    LabelRepair.Purpose("restore", task.StateSince)));
                break;
            case (not (TaskState.AwaitingAnswer or TaskState.AwaitingDecision or TaskState.NeedsHuman), true, _):
                actions.Add(new PurposedOutboxAction(
                    OutboxActionType.RemoveLabels,
                    new RemoveLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    LabelRepair.Purpose("clear", task.StateSince)));
                break;
        }

        if (labels.Contains(AgentLabels.NeedsSpec))
        {
            actions.Add(new PurposedOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, target, [WritableLabel.NeedsSpec]),
                ClearNeedsSpecPurpose));
        }

        // A purpose of its own, because a used key of clear-needs-spec would hide this removal for the whole attempt.
        if (labels.Contains(AgentLabels.Proposed))
        {
            actions.Add(new PurposedOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(repository, target, [WritableLabel.Proposed]),
                ClearProposedPurpose));
        }

        return actions;
    }
}
