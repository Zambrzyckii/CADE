using System.Text.Json;
using Cade.Adapters.ClaudeCode.Answers.Split;
using Cade.Adapters.ClaudeCode.Answers.Triage;
using Cade.Adapters.ClaudeCode.Answers.Verdict;
using Cade.Application.Agents;
using Cade.Domain.Agents;

namespace Cade.Adapters.ClaudeCode.Answers;

internal static class StructuredAnswers
{
    public static string SchemaFor(AnswerKind kind) => kind switch
    {
        AnswerKind.Verdict => ReviewVerdictSchema.Json,
        AnswerKind.Split => SplitSchema.Json,
        AnswerKind.Triage => TriageSchema.Json,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown answer kind."),
    };

    public static IStructuredAnswer? Read(AnswerKind kind, JsonElement output) => kind switch
    {
        AnswerKind.Verdict => VerdictReader.Read(output),
        AnswerKind.Split => SplitReader.Read(output),
        AnswerKind.Triage => TriageReader.Read(output),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown answer kind."),
    };
}
