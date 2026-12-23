namespace Cade.Adapters.OpenTelemetry;

public sealed class TelemetryOptions
{
    public const string SectionName = "Cade:Telemetry";

    public string OtlpEndpoint { get; set; } = "";
}
