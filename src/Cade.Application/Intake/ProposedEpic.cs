using Cade.Application.Outbox;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public static class ProposedEpic
{
    internal static readonly OutboxPurpose Purpose = OutboxPurpose.For("proposal");

    private const string TitlePrefix = "Split of ";

    // The create_issue action of the epic that CADE proposes in place of an issue whose change stayed too large. The epic
    // has the label agent:proposed, so nothing runs before the owner adds the label agent.
    public static NewOutboxAction ActionFor(RepositoryId repository, TaskKey task, TaskSpec spec, IssueNumber source) => new(
        OutboxActionType.CreateIssue,
        new CreateIssuePayload(
            Repository: repository,
            Body: new IssueBody(
                Title: TitleFor(spec.Title),
                Goal: $"Issue #{source} is too large for one pull request after a fix round. Plan it as an epic. "
                    + $"Its text follows.\n\n{SpecAppendix.Quoted(WithoutMarkers(spec.Body))}",
                AcceptanceCriteria:
                    $"- Every child fits the size limit of this project\n- The children together deliver #{source}",
                Kind: TaskKind.Epic,
                Area: null,
                OutOfScope: null),
            Parent: spec.Parent is { } parent && IssueTaskIds.TryRead(parent, out _, out var number)
                ? new IssueNumber(number)
                : null,
            DependsOnKeys: [],
            Label: IssueLabelKind.Proposed,
            ApprovedByCommentId: null,
            ReplacesTask: task),
        Purpose);

    // The cut can end the title on a word with a period, which the title rule refuses.
    private static TaskTitle TitleFor(TaskTitle title) => TaskTitle.Parse(
        string.Join(' ', (TitlePrefix + title.Value).Split(' ').Take(TaskTitle.MaxWords)).TrimEnd('.', ' '));

    // The text of an issue that CADE opened starts with its marker, and CreateIssueHandler refuses a body that holds one.
    private static string WithoutMarkers(string text) => string.Join(
        '\n', text.Split('\n').Where(line => !line.Contains(OutboxMarker.Prefix, StringComparison.Ordinal)));
}
