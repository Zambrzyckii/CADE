using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Verification;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Adapters.Postgres.Runs;

/// <summary>
/// A read throws <see cref="StoredDataException"/> for a stored value that is no valid JSON or that the domain refuses.
/// The error names the run whose row holds the value.
/// </summary>
internal static class RunEvidenceCodec
{
    private const string Table = "runs";
    private const string Replacement = "�";

    /// <summary>
    /// The name of the checks rung in reports stored before 2026-12-16.
    /// It is read as <see cref="ChecksRung.RungName"/>.
    /// </summary>
    private const string RetiredChecksRungName = "Verification";

    /// <summary>
    /// Enforces no nullability, so a string member of a stored row may read as null, and each read gives it a default.
    /// </summary>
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

    public static string Serialize(SplitProposal split) => JsonSerializer.Serialize(
        new SplitDto(
            [.. split.Children.Select(child => new SplitChildDto(
                Title: child.Body.Title.Value,
                Goal: child.Body.Goal,
                AcceptanceCriteria: child.Body.AcceptanceCriteria,
                Kind: child.Body.Kind,
                Area: child.Body.Area,
                OutOfScope: child.Body.OutOfScope,
                DependsOn: [.. child.DependsOn]))]),
        Options);

    public static string Serialize(IReadOnlyList<FindingVerdictItem> triage) =>
        JsonSerializer.Serialize(triage.Select(ToDto).ToArray(), Options);

    public static string Serialize(IssueBody issue) => JsonSerializer.Serialize(ToDto(issue), Options);

    public static string Serialize(IReadOnlyList<string> problems) => JsonSerializer.Serialize(problems, Options);

    /// <summary>
    /// Replaces NUL in a text parameter, which is no JSON document and so does not pass <see cref="Json.Database"/>.
    /// PostgreSQL text cannot hold that byte.
    /// </summary>
    internal static string? Clean(string? text) => text?.Replace("\0", Replacement, StringComparison.Ordinal);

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

    public static SplitProposal ReadSplit(string run, string json)
    {
        var dto = Read<SplitDto>(run: run, json: json, what: "split");
        var children = (dto.Children ?? [])
            .Select(child => child ?? throw new StoredDataException(
                table: Table, key: run, reason: "its split is invalid: a child is null"))
            .Select(child => new SplitChild(
                new IssueBody(
                    Title: Stored(run: run, what: "split", read: () => TaskTitle.Parse(child.Title ?? "")),
                    Goal: child.Goal ?? "",
                    AcceptanceCriteria: child.AcceptanceCriteria ?? "",
                    Kind: child.Kind,
                    Area: child.Area,
                    OutOfScope: child.OutOfScope),
                [.. child.DependsOn ?? []]))
            .ToList();
        return SplitProposal.TryCreate(children, out var split, out var problems)
            ? split
            : throw new StoredDataException(table: Table, key: run, reason: $"its split is invalid: {problems[0]}");
    }

    public static IReadOnlyList<string> ReadSplitProblems(string run, string json) =>
        [.. Read<string?[]>(run: run, json: json, what: "split problems").Select(problem => problem ?? "")];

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

    private static TriageItemDto ToDto(FindingVerdictItem item) => item switch
    {
        FindingVerdictItem.File filed => new TriageItemDto(
            Finding: filed.Finding.Value,
            Verdict: FindingVerdict.File,
            Reason: filed.Reason,
            Issue: ToDto(filed.Issue)),
        FindingVerdictItem.Reject rejected => new TriageItemDto(
            Finding: rejected.Finding.Value, Verdict: FindingVerdict.Reject, Reason: rejected.Reason),
        FindingVerdictItem.DuplicateOfFinding duplicate => new TriageItemDto(
            Finding: duplicate.Finding.Value,
            Verdict: FindingVerdict.Duplicate,
            Reason: duplicate.Reason,
            DuplicateOfFinding: duplicate.Original.Value),
        FindingVerdictItem.DuplicateOfIssue duplicate => new TriageItemDto(
            Finding: duplicate.Finding.Value,
            Verdict: FindingVerdict.Duplicate,
            Reason: duplicate.Reason,
            DuplicateOfIssue: duplicate.Original.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Unknown finding verdict item."),
    };

    private static TriageIssueDto ToDto(IssueBody issue) => new(
        Title: issue.Title.Value,
        Goal: issue.Goal,
        AcceptanceCriteria: issue.AcceptanceCriteria,
        Kind: issue.Kind,
        Area: issue.Area,
        OutOfScope: issue.OutOfScope);

    private static string RungNameOf(string? stored) => stored == RetiredChecksRungName ? ChecksRung.RungName : stored ?? "";

    private sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[]? Rungs);

    private sealed record RungDto(string Rung, RungStatus Status, string Summary, string? Details, string[]? Fired);

    private sealed record VerdictDto(
        ReviewApproval Decision, string[]? Reasons, MergeRecommendation Recommendation, FindingDto[]? Findings);

    private sealed record FindingDto(string Text, string? Path);

    private sealed record SplitDto(SplitChildDto?[]? Children);

    private sealed record SplitChildDto(
        string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope, int[]? DependsOn);

    private sealed record TriageItemDto(
        long Finding,
        FindingVerdict Verdict,
        string Reason,
        TriageIssueDto? Issue = null,
        long? DuplicateOfFinding = null,
        int? DuplicateOfIssue = null);

    private sealed record TriageIssueDto(
        string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope);
}
