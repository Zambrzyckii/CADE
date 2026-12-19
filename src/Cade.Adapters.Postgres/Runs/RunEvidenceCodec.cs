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

    // No nullability is enforced, so a string member of a stored row may read as null, and each read keeps its default.
    private static readonly JsonSerializerOptions Options = new(Json.Database)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public static string Serialize(VerificationReport report) => JsonSerializer.Serialize(
        new ReportDto(
            report.VerifierRun?.Value, report.Passed,
            [.. report.Rungs.Select(rung => new RungDto(
                Rung: rung.Rung, Status: rung.Status, Summary: rung.Summary, Details: rung.Details, Fired: [.. rung.Fired]))]),
        Options);

    public static string Serialize(ReviewVerdict verdict) => JsonSerializer.Serialize(
        new VerdictDto(
            verdict.Approval, [.. verdict.Reasons], verdict.Recommendation,
            [.. verdict.Findings.Select(finding => new FindingDto(Text: finding.Text, Path: finding.Path))]),
        Options);

    // PostgreSQL text cannot hold a NUL byte, and a text parameter that is no JSON document does not pass Json.Database.
    internal static string? Clean(string? text) => text?.Replace("\0", Replacement, StringComparison.Ordinal);

    // A stored value that is no valid JSON or that the domain refuses throws StoredDataException naming the run whose row
    // holds it.
    public static RunId ReadRunId(string id) => Stored(run: id, what: "id", read: () => RunId.Parse(id));

    public static VerificationReport ReadVerification(string run, string json)
    {
        var dto = Read<ReportDto>(run: run, json: json, what: "verification");
        return new VerificationReport(
            dto.VerifierRun is { } verifier ? Stored(run: run, what: "verification", read: () => RunId.Parse(verifier)) : null,
            [.. (dto.Rungs ?? []).Select(rung => new RungResult(
                Rung: RungNameOf(rung.Rung),
                Status: rung.Status,
                Summary: rung.Summary ?? "",
                Details: rung.Details,
                Fired: [.. (rung.Fired ?? []).Select(fired => fired ?? "")]))]);
    }

    public static ReviewVerdict ReadVerdict(string run, string json)
    {
        var dto = Read<VerdictDto>(run: run, json: json, what: "verdict");
        return ReviewVerdict.TryCreate(
            approval: dto.Decision,
            reasons: [.. (dto.Reasons ?? []).Select(reason => reason ?? "")],
            recommendation: dto.Recommendation,
            findings: [.. (dto.Findings ?? []).Select(finding => new ReviewFinding(
                Text: finding.Text ?? "", Path: finding.Path))],
            verdict: out var verdict,
            problem: out var problem)
            ? verdict
            : throw new StoredDataException(table: Table, key: run, reason: $"its verdict is invalid: {problem.TrimEnd('.')}");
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

    private static T Read<T>(string run, string json, string what) =>
        Json.Read<T>(json: json, options: Options, table: Table, key: run, what: what)
            ?? throw new StoredDataException(table: Table, key: run, reason: $"its {what} is empty");

    private static string RungNameOf(string? stored) => stored == RetiredChecksRungName ? ChecksRung.RungName : stored ?? "";

    private sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[]? Rungs);

    private sealed record RungDto(string Rung, RungStatus Status, string Summary, string? Details, string[]? Fired);

    private sealed record VerdictDto(
        ReviewApproval Decision, string[]? Reasons, MergeRecommendation Recommendation, FindingDto[]? Findings);

    private sealed record FindingDto(string Text, string? Path);
}
