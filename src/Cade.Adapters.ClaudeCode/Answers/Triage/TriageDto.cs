using Cade.Domain.Findings.Triage;

namespace Cade.Adapters.ClaudeCode.Answers.Triage;

internal sealed record TriageDto(VerdictDto[] Verdicts)
{
    // Null for a null verdict, because RespectNullableAnnotations does not reach the items of an array.
    public UncheckedTriage? ToTriage() =>
        Verdicts.Any(verdict => verdict is null)
            ? null
            : new UncheckedTriage([.. Verdicts.Select(verdict => verdict.ToVerdict())]);
}
