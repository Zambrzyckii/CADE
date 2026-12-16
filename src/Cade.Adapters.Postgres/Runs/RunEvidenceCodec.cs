using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Verification;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Errors;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Adapters.Postgres.Runs;

internal static class RunEvidenceCodec
{
    private const string Replacement = "�";

    // Reports stored before 2026-12-16 name the checks rung Verification. They are read as Checks.
    private const string RetiredChecksRungName = "Verification";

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
            verdict.Approval, [.. verdict.Reasons.Select(Clean)], verdict.Recommendation,
            [.. verdict.Findings.Select(finding => new FindingDto(Clean(finding.Text), Clean(finding.Path)))]),
        Options);

    public static VerificationReport ReadVerification(string json)
    {
        var dto = Read<ReportDto>(json, "verification report");
        return new VerificationReport(
            dto.VerifierRun is null ? null : RunId.Parse(dto.VerifierRun),
            [.. (dto.Rungs ?? []).Select(rung => new RungResult(
                RungNameOf(rung.Rung), rung.Status, rung.Summary ?? "", rung.Details, [.. (rung.Fired ?? []).Select(fired => fired ?? "")]))]);
    }

    public static ReviewVerdict ReadVerdict(string json)
    {
        var dto = Read<VerdictDto>(json, "verdict");
        return ReviewVerdict.Create(
            dto.Decision,
            [.. (dto.Reasons ?? []).Select(reason => reason ?? "")],
            dto.Recommendation,
            [.. (dto.Findings ?? []).Select(finding => new ReviewFinding(finding.Text ?? "", finding.Path))]);
    }

    private static T Read<T>(string json, string what)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidInputException($"The stored {what} is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidInputException($"The stored {what} cannot be read: {exception.Message}");
        }
    }

    private static string RungNameOf(string? stored) => stored == RetiredChecksRungName ? ChecksRung.RungName : stored ?? "";

    // jsonb cannot hold the escape \u0000, so a NUL from a check or the reviewer would fail the whole save.
    internal static string? Clean(string? text) => text?.Replace("\0", Replacement, StringComparison.Ordinal);

    private sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[]? Rungs);

    private sealed record RungDto(string? Rung, RungStatus Status, string? Summary, string? Details, string?[]? Fired);

    private sealed record VerdictDto(ReviewApproval Decision, string?[]? Reasons, MergeRecommendation Recommendation, FindingDto[]? Findings);

    private sealed record FindingDto(string? Text, string? Path);
}
