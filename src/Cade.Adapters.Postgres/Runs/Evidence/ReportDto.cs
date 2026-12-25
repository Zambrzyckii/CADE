namespace Cade.Adapters.Postgres.Runs.Evidence;

internal sealed record ReportDto(string? VerifierRun, bool Passed, RungDto[]? Rungs);
