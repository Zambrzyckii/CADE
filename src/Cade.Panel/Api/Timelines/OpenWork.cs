using Cade.Panel.Api.Runs;

namespace Cade.Panel.Api.Timelines;

// Since is null for a night, whose open bar starts with its earliest bar. LiveRuns is empty while a stage runs without a run.
internal sealed record OpenWork(string Lane, string Word, DateTimeOffset? Since, IReadOnlyList<RunLineDto> LiveRuns);
