using Cade.Application.Outbox;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Secrets;

namespace Cade.Application.Night;

public static class TriageAnswers
{
    // The triage runs in a sandbox that holds the Claude token and its text is agent influenced, so the whole answer is
    // redacted before it is checked, stored or filed. A redaction that breaks a rule therefore refuses the answer.
    // Each issue is checked again as it will be filed, because the outbox and the intake would refuse it only after the
    // verdict is stored, and a finding is judged once.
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

    // A key prefix in the text of the finding is no problem here. No other answer of the triage could remove it, so it would
    // hold back every later triage, and the outbox refuses that one issue.
    private static IEnumerable<string> FilingProblems(IssueBody issue)
    {
        var problems = TriageAnswer.SpecProblems(issue);
        return CreateIssueHandler.Check(issue, parent: null, dependsOn: [], SecretSet.Empty) is { Secret: null } refusal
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
