using Cade.Domain.Findings;

namespace Cade.Application.Night;

public static class TriageAnswers
{
    // The triage runs in a sandbox that holds the Claude token and its text is agent influenced, so the whole answer is
    // redacted before it is checked, stored or filed. A redaction that breaks a rule therefore refuses the answer.
    public static TriageAnswer For(UncheckedTriage returned, TriageInput input, Func<string, string> redact) =>
        TriageAnswer.Create(
            returned: new UncheckedTriage([.. returned.Verdicts.Select(verdict => Redact(verdict, redact))]),
            toJudge: [.. input.ToJudge.Select(finding => finding.Key)],
            context: [.. input.Context.Select(judged => judged.Finding.Key)]);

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
