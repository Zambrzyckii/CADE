namespace Cade.Adapters.Postgres.Night;

internal sealed record GateDto(bool Open, int Count, int MergedAsIs, int? Share, string Rule);
