using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Runs;

internal sealed record RunResponseDto(
    RunLineDto Line, TaskLineDto? Task, string? Repository, string? RecordPath, int EventsHeld, bool HasGaps);
