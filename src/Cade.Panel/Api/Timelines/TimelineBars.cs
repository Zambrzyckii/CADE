using System.Globalization;
using Cade.Application.Panel.Timelines;
using Cade.Application.Telemetry;
using Cade.Domain.Runs;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Runs;

namespace Cade.Panel.Api.Timelines;

internal static class TimelineBars
{
    public const string StageLane = "stage";
    public const string NightLane = "night";
    public const string NightWord = "night";

    private const string RunLane = "run";
    private const string StepLane = "step";
    private const string DeliveryLane = "delivery";

    // Null when the spans and the live runs give no bar. An open bar without a start of its own makes no timeline alone.
    public static TimelineDto? Of(IReadOnlyList<SpanRecord> spans, OpenWork? open, DateTimeOffset now)
    {
        SpanRecord[] drawn = [.. spans.Where(IsDrawn)];
        var live = NotStored(open?.LiveRuns ?? [], drawn);

        List<DateTimeOffset> starts = [.. drawn.Select(span => span.StartedAt), .. live.Select(line => line.StartedAt)];
        if (open?.Since is { } since)
        {
            starts.Add(since);
        }

        if (starts.Count == 0)
        {
            return null;
        }

        var origin = starts.Min();
        var working = open is null ? [] : OpenBars(open: open, live: live, origin: origin, now: now);
        var stored = StoredBars(drawn, origin, LostLeaseTraces(spans));
        TimelineBarDto[] bars = [.. working.Concat(stored).OrderBy(bar => bar.StartMs)];
        return new TimelineDto(origin, bars.Max(bar => bar.StartMs + bar.DurationMs), bars);
    }

    // The spans of the traces that belong to one attempt, found by the attempt span or by a run of the attempt.
    public static IReadOnlyList<SpanRecord> OfAttempt(
        IReadOnlyList<SpanRecord> spans, int attempt, IReadOnlySet<string> runs) =>
        TracesWith(spans, span => IsAttemptSpan(span, attempt) || IsSpanOfRun(span, runs));

    public static IReadOnlyList<SpanRecord> OfNight(
        IReadOnlyList<SpanRecord> spans, DateOnly night, string repository, IReadOnlySet<string> runs) =>
        TracesWith(spans, span => IsNightSpan(span, night, repository) || IsSpanOfRun(span, runs));

    private static bool IsDrawn(SpanRecord span) =>
        SpanKinds.TryOf(span.Name, out var kind, out _) && kind != SpanKind.Attempt;

    private static RunLineDto[] NotStored(IReadOnlyList<RunLineDto> live, IReadOnlyList<SpanRecord> drawn)
    {
        var stored = drawn.Select(RunOf).OfType<string>().ToHashSet();
        return [.. live.Where(line => !stored.Contains(line.Id))];
    }

    private static IEnumerable<TimelineBarDto> OpenBars(
        OpenWork open, IReadOnlyList<RunLineDto> live, DateTimeOffset origin, DateTimeOffset now)
    {
        var whole = OpenBar(
            lane: open.Lane, word: open.Word, role: StageRole(open.Word), since: open.Since ?? origin, origin: origin, now: now);
        var runs = live.Select(line => OpenRunBar(line: line, origin: origin, now: now));
        return [whole, .. runs];
    }

    private static TimelineBarDto OpenRunBar(RunLineDto line, DateTimeOffset origin, DateTimeOffset now)
    {
        var bar = OpenBar(lane: RunLane, word: line.Kind!, role: line.Role, since: line.StartedAt, origin: origin, now: now);
        return bar with { Run = line.Id };
    }

    private static TimelineBarDto OpenBar(
        string lane, string word, string? role, DateTimeOffset since, DateTimeOffset origin, DateTimeOffset now) => new(
        Lane: lane, Word: word, Role: role, StartMs: Milliseconds(since - origin), DurationMs: Milliseconds(now - since),
        Failed: false, Stopped: false, Open: true, Run: null, ReadyMs: null, FirstOutputMs: null);

    private static HashSet<string> LostLeaseTraces(IReadOnlyList<SpanRecord> spans) =>
        [.. spans.Where(IsAttemptThatLostItsLease).Select(span => span.TraceId)];

    private static IEnumerable<TimelineBarDto> StoredBars(
        IReadOnlyList<SpanRecord> drawn, DateTimeOffset origin, IReadOnlySet<string> lostLeases)
    {
        var runRoles = drawn.ToDictionary(span => (span.TraceId, span.SpanId), RunRoleOf);
        return drawn.Select(span => StoredBar(span: span, origin: origin, runRoles: runRoles, lostLeases: lostLeases));
    }

    private static TimelineBarDto StoredBar(
        SpanRecord span, DateTimeOffset origin, IReadOnlyDictionary<(string Trace, string Span), string?> runRoles,
        IReadOnlySet<string> lostLeases)
    {
        SpanKinds.TryOf(span.Name, out var kind, out var name);
        var (lane, word, role) = kind switch
        {
            SpanKind.Stage => (StageLane, name, StageRole(name)),
            SpanKind.Run => (RunLane, name, RunRoleOf(span)),
            SpanKind.Step => (StepLane, name, ParentRole(span, runRoles)),
            SpanKind.Delivery => (DeliveryLane, name, null),
            SpanKind.Night => (NightLane, NightWord, null),
            _ => throw new InvalidOperationException($"A span of the kind {kind} is no bar."),
        };
        var isStopped = IsStoppedStage(span, kind, lostLeases);
        var isFailed = span.Failed || HasFailedResult(span: span, kind: kind, word: name);
        return new TimelineBarDto(
            Lane: lane,
            Word: word,
            Role: role,
            StartMs: Milliseconds(span.StartedAt - origin),
            DurationMs: Milliseconds(span.Duration),
            Failed: isFailed && !isStopped,
            Stopped: isStopped,
            Open: false,
            Run: kind == SpanKind.Run ? RunOf(span) : null,
            ReadyMs: MarkOf(span, SpanAttributes.EnvironmentReady),
            FirstOutputMs: MarkOf(span, SpanAttributes.FirstOutput));
    }

    private static bool IsStoppedStage(SpanRecord span, SpanKind kind, IReadOnlySet<string> lostLeases)
    {
        if (kind != SpanKind.Stage || !span.Failed)
        {
            return false;
        }

        return !span.Texts.ContainsKey(SpanAttributes.NextState) && lostLeases.Contains(span.TraceId);
    }

    private static bool HasFailedResult(SpanRecord span, SpanKind kind, string word) => kind switch
    {
        SpanKind.Stage => word == TaskStateNames.Name(TaskState.Verifying) && IsSentBack(span),
        SpanKind.Step => HasWrongOutcome(span),
        _ => false,
    };

    private static bool IsSentBack(SpanRecord span)
    {
        if (!span.Texts.TryGetValue(SpanAttributes.NextState, out var word))
        {
            return false;
        }

        return TaskStateNames.TryParse(word, out var next) && next is TaskState.Fixing or TaskState.NeedsHuman;
    }

    private static bool HasWrongOutcome(SpanRecord span)
    {
        if (!span.Texts.TryGetValue(SpanAttributes.Outcome, out var word))
        {
            return false;
        }

        return RunOutcomeNames.TryParse(word, out var outcome) && outcome.WentWrong;
    }

    private static string? StageRole(string word) =>
        word == TaskStateNames.Name(TaskState.Verifying) ? RoleWords.ChecksRole : null;

    private static string? RunRoleOf(SpanRecord span)
    {
        if (!SpanKinds.TryOf(span.Name, out var kind, out var word) || kind != SpanKind.Run)
        {
            return null;
        }

        return RunKindNames.TryParse(word, out var run) ? RoleWords.RoleOf(run) : null;
    }

    private static string? ParentRole(SpanRecord step, IReadOnlyDictionary<(string Trace, string Span), string?> runRoles) =>
        step.ParentSpanId is { } parent ? runRoles.GetValueOrDefault((step.TraceId, parent)) : null;

    private static long? MarkOf(SpanRecord span, string name) =>
        span.Marks.FirstOrDefault(mark => mark.Name == name) is { } found ? Milliseconds(found.At - span.StartedAt) : null;

    private static long Milliseconds(TimeSpan time) => Math.Max(0, (long)time.TotalMilliseconds);

    private static IReadOnlyList<SpanRecord> TracesWith(IReadOnlyList<SpanRecord> spans, Func<SpanRecord, bool> belongs)
    {
        var traces = spans.Where(belongs).Select(span => span.TraceId).ToHashSet();
        return [.. spans.Where(span => traces.Contains(span.TraceId))];
    }

    private static bool IsAttemptThatLostItsLease(SpanRecord span) =>
        IsOfKind(span, SpanKind.Attempt) && span.Texts.GetValueOrDefault(SpanAttributes.State) == Spans.LeaseLost;

    private static bool IsAttemptSpan(SpanRecord span, int attempt) =>
        IsOfKind(span, SpanKind.Attempt) && span.Numbers.GetValueOrDefault(SpanAttributes.Attempt) == attempt;

    private static bool IsSpanOfRun(SpanRecord span, IReadOnlySet<string> runs) =>
        RunOf(span) is { } run && runs.Contains(run);

    private static bool IsNightSpan(SpanRecord span, DateOnly night, string repository)
    {
        if (!IsOfKind(span, SpanKind.Night))
        {
            return false;
        }

        var date = night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var named = span.Texts.GetValueOrDefault(SpanAttributes.Repository);
        var isOfNight = span.Texts.GetValueOrDefault(SpanAttributes.Night) == date;
        return isOfNight && string.Equals(named, repository, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOfKind(SpanRecord span, SpanKind kind) =>
        SpanKinds.TryOf(span.Name, out var found, out _) && found == kind;

    private static string? RunOf(SpanRecord span) => span.Texts.GetValueOrDefault(SpanAttributes.Run);
}
