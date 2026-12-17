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
    private const string Table = "runs";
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

    // A stored value that is no valid JSON or that the domain refuses throws StoredDataException naming the run whose row
    // holds it.
    public static RunId ReadRunId(string id) => Stored(run: id, what: "id", read: () => RunId.Parse(id));

    public static VerificationReport ReadVerification(string run, string json)
    {
        var dto = Read<ReportDto>(run: run, json: json, what: "verification");
        return new VerificationReport(
            dto.VerifierRun is { } verifier ? Stored(run: run, what: "verification", read: () => RunId.Parse(verifier)) : null,
            [.. (dto.Rungs ?? []).Select(rung => new RungResult(
                RungNameOf(rung.Rung), rung.Status, rung.Summary ?? "", rung.Details, [.. (rung.Fired ?? []).Select(fired => fired ?? "")]))]);
    }

    public static ReviewVerdict ReadVerdict(string run, string json)
    {
        var dto = Read<VerdictDto>(run: run, json: json, what: "verdict");
        return ReviewVerdict.TryCreate(
            approval: dto.Decision,
            reasons: [.. (dto.Reasons ?? []).Select(reason => reason ?? "")],
            recommendation: dto.Recommendation,
            findings: [.. (dto.Findings ?? []).Select(finding => new ReviewFinding(finding.Text ?? "", finding.Path))],
            verdict: out var verdict,
            problem: out var problem)
            ? verdict
            : throw new StoredDataException(table: Table, key: run, reason: $"its verdict is invalid: {problem.TrimEnd('.')}");
    }

    private static T Read<T>(string run, string json, string what)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw new StoredDataException(table: Table, key: run, reason: $"its {what} is empty");
        }
        catch (JsonException exception)
        {
            throw Invalid(run: run, what: what, exception: exception);
        }
    }

    private static T Stored<T>(string run, string what, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (InvalidInputException exception)
        {
            throw Invalid(run: run, what: what, exception: exception);
        }
    }

    private static StoredDataException Invalid(string run, string what, Exception exception) => new(
        table: Table, key: run, reason: $"its {what} is invalid: {exception.Message.TrimEnd('.')}", innerException: exception);

    private static string RungNameOf(string? stored) => stored == RetiredChecksRungName ? ChecksRung.RungName : stored ?? "";

    // jsonb cannot hold the escape \u0000, so a NUL from a check or the reviewer would fail the whole save.
    internal static string? Clean(string? text) => text?.Replace("\0", Replacement, StringComparison.Ordinal);

    private sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[]? Rungs);

    private sealed record RungDto(string? Rung, RungStatus Status, string? Summary, string? Details, string?[]? Fired);

    private sealed record VerdictDto(ReviewApproval Decision, string?[]? Reasons, MergeRecommendation Recommendation, FindingDto[]? Findings);

    private sealed record FindingDto(string? Text, string? Path);
}
