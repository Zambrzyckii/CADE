using System.Globalization;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;

namespace Cade.Application.Night;

public static class FindingIssues
{
    internal static readonly OutboxPurpose FilePurpose = OutboxPurpose.For("file");

    // The issue of the triage with the finding below its goal. TaskSpec reads headings and knows no fence, so every line of
    // the finding is quoted, and the fence keeps GitHub from rendering a mention, a link or an image in it. The fields of the
    // triage stay Markdown, so CommentText.Inert escapes HTML comments and, as far as it can, tags, brackets and mentions.
    // Invisible characters and the other forms that the comment of Inert names can still hide text from the owner.
    // The outbox refuses an issue with the prefix of an Anthropic key for good, so the keys are masked. The mask can take a
    // whole line, so each text is masked on its own and before Inert, which has to see the code that is left.
    public static IssueBody BodyFor(IssueBody fromTriage, FindingSummary finding) => fromTriage with
    {
        Title = TaskTitle.Parse(SecretPatterns.RedactAnthropicKeysInTitle(fromTriage.Title.Value)),
        Goal = GoalFor(fromTriage.Goal, finding),
        AcceptanceCriteria = RequiredField(fromTriage.AcceptanceCriteria),
        Area = fromTriage.Area is { } area ? Field(area) : null,
        OutOfScope = fromTriage.OutOfScope is { } outOfScope ? Field(outOfScope) : null,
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

    private static string GoalFor(string fromTriage, FindingSummary finding) =>
        RequiredField(fromTriage) is { Length: > 0 } goal
            ? $"{goal}\n\n{Introduction(finding)}\n\n"
                + CommentText.Fenced(SpecAppendix.Quoted(OutboxMarker.WithoutMarkers(Report(finding))))
            : "";

    // Empty when the mask leaves no word, so that TriageAnswers finds the section missing and refuses the answer.
    private static string RequiredField(string text)
    {
        var masked = SecretPatterns.RedactAnthropicKeys(text);
        return masked.Any(char.IsLetterOrDigit) ? CommentText.Inert(masked) : "";
    }

    private static string Field(string text) => CommentText.Inert(SecretPatterns.RedactAnthropicKeys(text));

    // The id has no '#', which GitHub would turn into a link to an issue.
    private static string Introduction(FindingSummary finding) => string.Create(
        CultureInfo.InvariantCulture,
        $"Finding {finding.Key} from the {FindingSourceNames.Name(finding.Source)} of {finding.CreatedAt:yyyy-MM-dd}:");

    private static string Report(FindingSummary finding)
    {
        List<string> parts = [SecretPatterns.RedactAnthropicKeys(finding.Text)];
        if (finding.Path is { } path)
        {
            parts.Add($"Path: {Text.Shorten(SecretPatterns.RedactAnthropicKeys(path), TriageEntries.MaxPathBytes)}");
        }

        if (finding.Evidence is { } evidence)
        {
            parts.Add($"Evidence:\n{SecretPatterns.RedactAnthropicKeys(evidence)}");
        }

        return string.Join("\n\n", parts);
    }
}
