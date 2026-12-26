using System.Globalization;
using Cade.Application.Panel;
using Cade.Application.Panel.LiveView;
using Cade.Application.Runs.Events;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Errors;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Runs;

internal static class RunLines
{
    public const string LiveStatus = "live";

    private const string InterruptedStatus = "interrupted";
    private const string EndedStatus = "ended";
    private const string PassedOutcome = "passed";
    private const string FailedOutcome = "failed";
    private const string ChecksSuffix = "/checks";

    public static string TextOf(RungResult rung) => $"{rung.Rung}, {rung.Summary}";

    public static IReadOnlyList<RunLineDto> LinesOf(RunRow run)
    {
        var line = new RunLineDto(
            Id: run.Id.Value,
            Role: RoleWords.RoleOf(run.Kind),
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
            Role: RoleWords.RoleOf(kind),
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

    private static RunLineDto ChecksOf(RunRow run, RunLineDto line, VerificationReport report) => line with
    {
        Id = report.VerifierRun?.Value ?? run.Id.Value + ChecksSuffix,
        Role = RoleWords.ChecksRole,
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

    // A task id that ends in a word of a kind does not count, because the stamp of an implement run is too long for an int.
    private static RunKind KindOf(RunId run)
    {
        if (run.Value.Split('-') is not [.., var word, var number])
        {
            return RunKind.Implement;
        }

        if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return RunKind.Implement;
        }

        return RunKindNames.TryParse(word, out var kind) ? kind : RunKind.Implement;
    }
}
