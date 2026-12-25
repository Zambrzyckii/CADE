using System.Text.Json;
using Cade.Application.Night;

namespace Cade.Adapters.Postgres.Night;

/// <summary>Has no read, because only a human reads the column jobs.gate.</summary>
internal static class JobCodec
{
    public static string Serialize(SelfStartResult gate) => JsonSerializer.Serialize(
        new GateDto(
            Open: gate.IsOpen, Count: gate.Total, MergedAsIs: gate.MergedAsIs, Share: gate.SharePercent, Rule: gate.Rule),
        Json.Database);

    private sealed record GateDto(bool Open, int Count, int MergedAsIs, int? Share, string Rule);
}
