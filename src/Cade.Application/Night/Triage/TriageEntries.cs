using Cade.Application.Intake.PostedComments;
using Cade.Domain.Findings;

namespace Cade.Application.Night.Triage;

/// <summary>
/// <see cref="TriageInput"/> measures an entry with the text that the triage prompt renders.
/// Everything an agent or a GitHub user wrote stands in a fence or on one line, so it cannot look like an entry of its own.
/// </summary>
internal static class TriageEntries
{
    public const string Separator = "\n\n";
    public const string IssueSeparator = "\n";

    /// <summary>
    /// The longest path Linux takes.
    /// The path of a reviewer's finding has no limit of its own.
    /// Without this one a single finding could pass the byte budget and wait for ever.
    /// </summary>
    public const int MaxPathBytes = 4096;

    private const int MaxIssueTitleLength = 120;

    public static string ForFinding(FindingSummary finding)
    {
        List<string> blocks = [$"### Finding {finding.Key}", Facts(finding), CommentText.Fenced(finding.Text)];
        if (finding.Evidence is { } evidence)
        {
            blocks.Add("Evidence:");
            blocks.Add(CommentText.Fenced(evidence));
        }

        return string.Join(Separator, blocks);
    }

    /// <summary>
    /// The heading differs from the one of a finding to judge, so that nobody takes it for one.
    /// The evidence stays out, because the verdict is already given.
    /// </summary>
    public static string ForJudgedFinding(JudgedFinding judged) => string.Join(
        Separator,
        $"### Judged finding {judged.Finding.Key}",
        $"{Facts(judged.Finding)}\n- verdict: {FindingVerdictNames.Name(judged.Verdict)}",
        CommentText.Fenced(judged.Finding.Text),
        "Reason of the verdict:",
        CommentText.Fenced(judged.Reason));

    public static string ForIssue(OpenIssue issue) =>
        $"- #{issue.Number} {Text.FirstLine(Text.OneLine(issue.Title), MaxIssueTitleLength)}";

    private static string Facts(FindingSummary finding)
    {
        List<string> facts = [$"- source: {FindingSourceNames.Name(finding.Source)}"];
        if (finding.Path is { } path)
        {
            facts.Add($"- path: {Text.Shorten(Text.OneLine(path), MaxPathBytes)}");
        }

        if (finding.Category is { } category)
        {
            facts.Add($"- category: {category}");
        }

        return string.Join('\n', facts);
    }
}
