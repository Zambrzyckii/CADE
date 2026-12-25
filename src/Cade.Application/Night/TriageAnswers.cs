using Cade.Application.Outbox;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Secrets;

namespace Cade.Application.Night;

public static class TriageAnswers
{
    /// <summary>
    /// The whole answer is redacted before it is checked, stored or filed, so a redaction that breaks a rule refuses the answer.
    /// The triage runs in a sandbox that holds the Claude token, and an agent shapes its text.
    /// Each issue is checked again as it will be filed, because a finding is judged once.
    /// The outbox and the intake would refuse the issue only after the verdict is stored.
    /// </summary>
    public static TriageAnswer For(UncheckedTriage returned, TriageInput input, Func<string, string> redact)
    {
        var answer = TriageAnswer.Create(
            returned: new UncheckedTriage([.. returned.Verdicts.Select(verdict => Redact(verdict, redact))]),
            toJudge: [.. input.ToJudge.Select(finding => finding.Key)],
            context: [.. input.Context.Select(judged => judged.Finding.Key)]);
        if (answer is not TriageAnswer.Accepted accepted)
        {
            return answer;
        }

        var findings = input.ToJudge.ToDictionary(finding => finding.Key);
        var problems = accepted.Items
            .OfType<FindingVerdictItem.File>()
            .SelectMany(file => FilingProblems(FindingIssues.BodyFor(file.Issue, findings[file.Finding]))
                .Select(problem => TriageAnswer.ProblemOf(file.Finding, problem)))
            .ToList();
        return problems.Count == 0 ? accepted : new TriageAnswer.Refused(problems);
    }

    private static IEnumerable<string> FilingProblems(IssueBody issue)
    {
        var problems = TriageAnswer.SpecProblems(issue);
        return CreateIssueHandler.Check(issue, parent: null, dependsOn: [], SecretSet.Empty) is { } refusal
            ? [.. problems, $"the issue cannot be filed, {refusal.Reason}"]
            : problems;
    }

    private static UncheckedVerdict Redact(UncheckedVerdict verdict, Func<string, string> redact) => verdict with
    {
        Reason = redact(verdict.Reason),
        Issue = verdict.Issue is not { } issue
            ? null
            : new UncheckedIssue(
                Title: redact(issue.Title),
                Goal: redact(issue.Goal),
                AcceptanceCriteria: redact(issue.AcceptanceCriteria),
                Kind: issue.Kind,
                Area: issue.Area is null ? null : redact(issue.Area),
                OutOfScope: issue.OutOfScope is null ? null : redact(issue.OutOfScope)),
    };
}
