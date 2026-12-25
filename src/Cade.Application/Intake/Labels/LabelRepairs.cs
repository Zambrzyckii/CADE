using Cade.Application.Intake.Failures;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake.Labels;

public sealed class LabelRepairs(FailureReports failureReports, ILogger<IssuePoller> logger)
{
    internal static readonly OutboxPurpose ClearNeedsSpecPurpose = OutboxPurpose.For("clear-needs-spec");
    internal static readonly OutboxPurpose ClearProposedPurpose = OutboxPurpose.For("clear-proposed");

    /// <summary>listed must be read before tasks, so a repair follows the newer state, which the outbox checks again.</summary>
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

    /// <summary>
    /// A task in needs_human waits for the owner only once its failure report is written, and that report adds the label.
    /// So the switch neither restores nor clears the label before <see cref="IssueTask.FailureReported"/>.
    /// The removal of the proposed label has a purpose of its own, because a used key of the needs-spec removal would hide it.
    /// </summary>
    private static List<PurposedOutboxAction> RepairsFor(RepositoryId repository, IssueTask task, IReadOnlyList<string> labels)
    {
        var actions = new List<PurposedOutboxAction>();
        var target = IssueTarget.Issue(task.Issue.Value);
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
