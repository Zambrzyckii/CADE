namespace Cade.Application.Night;

public sealed class NightOptions
{
    public const string SectionName = "Cade:Night";

    public string WindowStart { get; set; } = "01:00";

    public string WindowEnd { get; set; } = "05:00";

    public decimal MaxCostUsdPerNight { get; set; } = 10;

    public int MaxRunsPerNight { get; set; } = 3;

    public int PollSeconds { get; set; } = 300;
}
