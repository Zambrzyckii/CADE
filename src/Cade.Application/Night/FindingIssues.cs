using System.Globalization;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;

namespace Cade.Application.Night;

public static class FindingIssues
{
    internal static readonly OutboxPurpose FilePurpose = OutboxPurpose.For("file");

    // The issue of the triage with the finding below its goal. TaskSpec reads headings and knows no fence, so every line of
    // the finding is quoted, and the fence keeps GitHub from rendering a mention, a link or an image in it. The fields of the
    // triage stay Markdown, so CommentText.Inert escapes HTML comments and, as far as it can, tags, brackets and mentions.
    // Invisible characters and the other forms that the comment of Inert names can still hide text from the owner.
    public static IssueBody BodyFor(IssueBody fromTriage, FindingSummary finding) => fromTriage with
    {
        Goal = $"{CommentText.Inert(fromTriage.Goal)}\n\n{Introduction(finding)}\n\n"
            + CommentText.Fenced(SpecAppendix.Quoted(OutboxMarker.WithoutMarkers(Report(finding)))),
        AcceptanceCriteria = CommentText.Inert(fromTriage.AcceptanceCriteria),
        Area = fromTriage.Area is { } area ? CommentText.Inert(area) : null,
        OutOfScope = fromTriage.OutOfScope is { } outOfScope ? CommentText.Inert(outOfScope) : null,
    };

    // The label is agent:proposed, so nothing runs before the owner adds the label agent.
    public static PurposedOutboxAction ActionFor(RepositoryId repository, FindingSummary finding, IssueBody body) => new(
        OutboxActionType.CreateIssue,
        new CreateIssuePayload(
            Repository: repository,
            Body: body,
            Parent: null,
            DependsOnKeys: [],
            Label: IssueLabelKind.Proposed,
            ApprovedByCommentId: null,
            ReplacesTask: null,
            Finding: finding.Key),
        FilePurpose);

    // The id has no '#', which GitHub would turn into a link to an issue.
    private static string Introduction(FindingSummary finding) => string.Create(
        CultureInfo.InvariantCulture,
        $"Finding {finding.Key} from the {FindingSourceNames.Name(finding.Source)} of {finding.CreatedAt:yyyy-MM-dd}:");

    private static string Report(FindingSummary finding)
    {
        List<string> parts = [finding.Text];
        if (finding.Path is { } path)
        {
            parts.Add($"Path: {Text.Shorten(path, TriageEntries.MaxPathBytes)}");
        }

        if (finding.Evidence is { } evidence)
        {
            parts.Add($"Evidence:\n{evidence}");
        }

        return string.Join("\n\n", parts);
    }
}
