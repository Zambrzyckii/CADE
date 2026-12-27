namespace Cade.Panel.Api.Timelines;

internal sealed record TimelineDto(DateTimeOffset StartedAt, long DurationMs, IReadOnlyList<TimelineBarDto> Bars);
