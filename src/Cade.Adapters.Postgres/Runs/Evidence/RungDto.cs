using Cade.Application.Verification.Ladder;

namespace Cade.Adapters.Postgres.Runs.Evidence;

internal sealed record RungDto(string Rung, RungStatus Status, string Summary, string? Details, string[]? Fired);
