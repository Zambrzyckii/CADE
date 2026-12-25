using System.Text.Json;
using Cade.Application.Agents;
using Cade.Domain.Agents;

namespace Cade.Adapters.ClaudeCode;

internal static class StructuredAnswers
{
    public static string SchemaFor(AnswerKind kind) => kind switch
    {
        AnswerKind.Verdict => ReviewVerdictSchema.Json,
        AnswerKind.Split => SplitSchema.Json,
        AnswerKind.Triage => TriageSchema.Json,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown answer kind."),
    };

    /// <summary>Null for output that breaks the schema of its kind.</summary>
    public static IStructuredAnswer? Read(AnswerKind kind, JsonElement output) => kind switch
    {
        AnswerKind.Verdict => VerdictReader.Read(output),
        AnswerKind.Split => SplitReader.Read(output),
        AnswerKind.Triage => TriageReader.Read(output),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown answer kind."),
    };
}
