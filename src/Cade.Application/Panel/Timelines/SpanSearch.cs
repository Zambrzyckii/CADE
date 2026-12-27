using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel.Timelines;

/// <summary>
/// A trace is picked by a span that carries the id of one of the runs, by the attempt span of the task,
/// or by the night span of one of the nights.
/// </summary>
public sealed record SpanSearch(IReadOnlyCollection<RunId> Runs, TaskId? Task, IReadOnlyCollection<DateOnly> Nights);
