namespace Cade.Panel.Api;

internal sealed record RunResponseDto(
    RunLineDto Line, TaskLineDto? Task, string? Repository, string? RecordPath, int EventsHeld, bool HasGaps);
