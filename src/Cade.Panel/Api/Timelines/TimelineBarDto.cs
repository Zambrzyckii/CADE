namespace Cade.Panel.Api.Timelines;

/// <summary>
/// Lane is stage, run, step, delivery or night. Word is the stored name of the state, the kind, the step or the action.
/// Role is null for a delivery, a night, a stage other than verifying and a step whose run span is not stored.
/// ReadyMs and FirstOutputMs count from the start of the bar, and only the step of the agent has them.
/// </summary>
internal sealed record TimelineBarDto(
    string Lane, string Word, string? Role, long StartMs, long DurationMs, bool Failed, bool Stopped, bool Open, string? Run,
    long? ReadyMs, long? FirstOutputMs);
