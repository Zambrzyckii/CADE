using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Verification;
using Cade.Domain.Reviews;

namespace Cade.Adapters.Postgres;

internal static class RunResultCodec
{
    private const string Replacement = "�";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public static string Serialize(VerificationReport report) => JsonSerializer.Serialize(
        new ReportDto(
            report.VerifierRun?.Value, report.Passed,
            [.. report.Rungs.Select(rung => new RungDto(
                Clean(rung.Rung), rung.Status, Clean(rung.Summary), Clean(rung.Details), [.. rung.Fired.Select(Clean)]))]),
        Options);

    public static string Serialize(ReviewVerdict verdict) => JsonSerializer.Serialize(
        new VerdictDto(
            verdict.Decision, [.. verdict.Reasons.Select(Clean)], verdict.Recommendation,
            [.. verdict.Findings.Select(finding => new FindingDto(Clean(finding.Text), Clean(finding.Path)))]),
        Options);

    // jsonb cannot hold the escape \u0000, so a NUL from a check or the reviewer would fail the whole save.
    private static string? Clean(string? text) => text?.Replace("\0", Replacement, StringComparison.Ordinal);

    private sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[] Rungs);

    private sealed record RungDto(string? Rung, RungStatus Status, string? Summary, string? Details, string?[] Fired);

    private sealed record VerdictDto(ReviewDecision Decision, string?[] Reasons, MergeRecommendation Recommendation, FindingDto[] Findings);

    private sealed record FindingDto(string? Text, string? Path);
}
