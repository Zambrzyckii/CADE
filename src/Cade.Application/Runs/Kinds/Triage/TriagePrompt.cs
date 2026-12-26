using System.Globalization;
using Cade.Application.Night.Triage;
using Cade.Application.Prompts;
using Cade.Application.Runs.Kinds.Sweep;
using Cade.Application.Verification;
using Cade.Domain.Repositories;

namespace Cade.Application.Runs.Kinds.Triage;

public sealed record TriagePrompt(
    RepositoryId Repository, ProjectInstructions Instructions, VerificationRules Rules, DateOnly Night, TriageInput Triage)
    : IPromptValues
{
    public const string FindingsPlaceholder = "findings";
    public const string ContextPlaceholder = "context";
    public const string OpenIssuesPlaceholder = "open_issues";
    public const string NoContext = "No finding was judged in that time.";
    public const string NoOpenIssues = "The repository has no open issue.";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        [TaskPrompt.RepositoryPlaceholder] = Repository.ToString(),
        [TaskPrompt.InstructionsPlaceholder] = Instructions.Text,
        [SizeLimitText.Placeholder] = SizeLimitText.For(Rules),
        [SweepPrompt.NightPlaceholder] = Night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        [FindingsPlaceholder] = string.Join(TriageEntries.Separator, Triage.ToJudge.Select(TriageEntries.ForFinding)),
        [ContextPlaceholder] = Triage.Context.Count == 0
            ? NoContext
            : string.Join(TriageEntries.Separator, Triage.Context.Select(TriageEntries.ForJudgedFinding)),
        [OpenIssuesPlaceholder] = Triage.Issues.Count == 0
            ? NoOpenIssues
            : string.Join(TriageEntries.IssueSeparator, Triage.Issues.Select(TriageEntries.ForIssue)),
    };
}
