namespace Apss.Worker.Config;

public sealed class ApssOptions
{
    public string Image { get; set; } = "";
    public string Network { get; set; } = "";
    public string ProxyUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public long MemoryBytes { get; set; }
    public double Cpus { get; set; }
    public int TimeoutSeconds { get; set; }
    public string HarnessPath { get; set; } = "";
    public string DataRoot { get; set; } = "";
    public string SecretsFile { get; set; } = "";
    public string CloneUrlTemplate { get; set; } = "";
}
