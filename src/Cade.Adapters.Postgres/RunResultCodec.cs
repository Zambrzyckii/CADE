using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Verification;
using Cade.Domain.Reviews;

namespace Cade.Adapters.Postgres;

internal static class RunResultCodec
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public static string Serialize(VerificationReport report) => JsonSerializer.Serialize(
        new ReportDto(
            report.VerifierRun?.Value, report.Passed,
            [.. report.Rungs.Select(rung => new RungDto(rung.Rung, rung.Status, rung.Summary, rung.Details, [.. rung.Fired]))]),
        Options);

    public static string Serialize(ReviewVerdict verdict) => JsonSerializer.Serialize(
        new VerdictDto(
            verdict.Decision, [.. verdict.Reasons], verdict.Recommendation,
            [.. verdict.Findings.Select(finding => new FindingDto(finding.Text, finding.Path))]),
        Options);

    private sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[] Rungs);

    private sealed record RungDto(string Rung, RungStatus Status, string Summary, string? Details, string[] Fired);

    private sealed record VerdictDto(ReviewDecision Decision, string[] Reasons, MergeRecommendation Recommendation, FindingDto[] Findings);

    private sealed record FindingDto(string Text, string? Path);
}
