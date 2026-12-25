using System.Globalization;
using Cade.Application.Panel;
using Cade.Application.Runs.Events;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Errors;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Panel.Api;

internal sealed record RunLineDto(
    string Id, string Role, string? Kind, TaskRefDto? Task, long? Job, int? Attempt, string? Model, DateTimeOffset StartedAt,
    long? DurationMs, decimal? CostUsd, int? Turns, int? ToolCalls, string Status, string? Outcome, string? Verdict,
    bool WentWrong, string? Reason, bool Asked, bool ProposedSplit)
{
    public const string LiveStatus = "live";
    public const string ReviewerRole = "reviewer";
    public const string PlannerRole = "planner";
    public const string TriageRole = "triage";

    /// <summary>Not a role of a run. A card names this author where no agent wrote what it shows.</summary>
    public const string CadeAuthor = "cade";

    private const string InterruptedStatus = "interrupted";
    private const string EndedStatus = "ended";
    private const string WriterRole = "writer";
    private const string SweepRole = "sweep";
    private const string ChecksRole = "checks";
    private const string PassedOutcome = "passed";
    private const string FailedOutcome = "failed";
    private const string ChecksSuffix = "/checks";

    public static string RoleOf(RunKind kind) => kind switch
    {
        RunKind.Implement or RunKind.Fix => WriterRole,
        RunKind.Review => ReviewerRole,
        RunKind.Plan => PlannerRole,
        RunKind.Sweep => SweepRole,
        RunKind.Triage => TriageRole,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind."),
    };

    public static string TextOf(RungResult rung) => $"{rung.Rung}, {rung.Summary}";

    /// <summary>The first line is the run. The line of its checks follows only for a run that holds their report.</summary>
    public static IReadOnlyList<RunLineDto> LinesOf(RunRow run)
    {
        var line = new RunLineDto(
            Id: run.Id.Value,
            Role: RoleOf(run.Kind),
            Kind: RunKindNames.Name(run.Kind),
            Task: TaskRefDto.For(run),
            Job: run.Job?.Value,
            Attempt: run.Attempt,
            Model: run.Model,
            StartedAt: run.StartedAt,
            DurationMs: (long)run.Duration.TotalMilliseconds,
            CostUsd: run.CostUsd,
            Turns: run.Turns,
            ToolCalls: run.ToolCalls,
            Status: EndedStatus,
            Outcome: RunOutcomeNames.Name(run.Outcome),
            Verdict: run is { Kind: RunKind.Review, Verdict: { } verdict } ? ReviewApprovalNames.Name(verdict.Approval) : null,
            WentWrong: run.Outcome.WentWrong,
            Reason: run.Error,
            Asked: run.Question is not null,
            ProposedSplit: run.HasSplit);
        return run.Verification is { } report ? [line, ChecksOf(run, line, report)] : [line];
    }

    /// <summary>
    /// For a run without a row.
    /// Every member that only the row knows is null, and <see cref="Model"/> is null too when the log never got the start.
    /// </summary>
    public static RunLineDto For(RunSummary run, bool isLive, TaskRefDto? task, DateTimeOffset startedAt)
    {
        var (kind, model, job, attempt) = run.Started?.Content switch
        {
            RunEventContent.TaskRunStarted start => (start.Kind, start.Model, (long?)null, (int?)start.Attempt),
            RunEventContent.JobRunStarted start => (start.Kind, start.Model, (long?)start.Job.Value, (int?)null),
            _ => (KindOf(run.Run), (string?)null, (long?)null, (int?)null),
        };
        return new RunLineDto(
            Id: run.Run.Value,
            Role: RoleOf(kind),
            Kind: RunKindNames.Name(kind),
            Task: task,
            Job: job,
            Attempt: attempt,
            Model: model,
            StartedAt: startedAt.ToUniversalTime(),
            DurationMs: null,
            CostUsd: null,
            Turns: null,
            ToolCalls: null,
            Status: isLive ? LiveStatus : InterruptedStatus,
            Outcome: null,
            Verdict: null,
            WentWrong: !isLive,
            Reason: null,
            Asked: false,
            ProposedSplit: false);
    }

    /// <summary>
    /// Throws <see cref="StoredDataException"/> for a report without <see cref="RunRow.VerifiedAt"/>.
    /// The two are written together, so one without the other is broken data.
    /// </summary>
    private static RunLineDto ChecksOf(RunRow run, RunLineDto line, VerificationReport report) => line with
    {
        Id = report.VerifierRun?.Value ?? run.Id.Value + ChecksSuffix,
        Role = ChecksRole,
        Kind = null,
        Model = null,
        StartedAt = run.VerifiedAt ?? throw new StoredDataException(
            table: "runs", key: run.Id.Value, reason: "its verification has no verifiedAt"),
        DurationMs = null,
        CostUsd = null,
        Turns = null,
        ToolCalls = null,
        Outcome = report.Passed ? PassedOutcome : FailedOutcome,
        Verdict = null,
        WentWrong = !report.Passed,
        Reason = report.Failures is [var first, ..] ? TextOf(first) : null,
        Asked = false,
        ProposedSplit = false,
    };

    /// <summary>
    /// Reads the kind from the form of the id, which is all that a lost start leaves.
    /// A task id that ends in a word of a kind does not count, because the stamp of an implement run is too long for an int.
    /// </summary>
    private static RunKind KindOf(RunId run) =>
        run.Value.Split('-') is [.., var word, var number]
        && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _)
        && RunKindNames.TryParse(word, out var kind)
            ? kind
            : RunKind.Implement;
}
