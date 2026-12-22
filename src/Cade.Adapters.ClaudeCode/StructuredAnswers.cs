using System.Text.Json;
using Cade.Application.Agents;
using Cade.Domain.Agents;

namespace Cade.Adapters.ClaudeCode;

// The one place that maps an AnswerKind to the schema Claude Code gets with --json-schema and to the reader of the answer.
internal static class StructuredAnswers
{
    public static string SchemaFor(AnswerKind kind) => kind switch
    {
        AnswerKind.Verdict => ReviewVerdictSchema.Json,
        AnswerKind.Split => SplitSchema.Json,
        AnswerKind.Triage => TriageSchema.Json,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown answer kind."),
    };

    // Null when the output breaks the schema of the kind.
    public static IStructuredAnswer? Read(AnswerKind kind, JsonElement output) => kind switch
    {
        AnswerKind.Verdict => VerdictReader.Read(output),
        AnswerKind.Split => SplitReader.Read(output),
        AnswerKind.Triage => TriageReader.Read(output),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown answer kind."),
    };
}
