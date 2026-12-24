using Cade.Domain.Runs;

namespace Cade.Application.Runs.Events;

public sealed record RunEvent(RunId Run, int Sequence, DateTimeOffset At, string? TraceParent, RunEventContent Content);
