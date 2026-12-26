using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Application.Panel.LiveView;

// Started is null when the log never got the first event of the run.
public sealed record RunSummary(RunId Run, RunEvent? Started, RunEvent Newest, int Held, bool HasGaps, bool IsFinished);
