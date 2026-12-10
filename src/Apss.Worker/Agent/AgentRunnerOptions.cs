namespace Apss.Worker.Agent;

public sealed record AgentRunnerOptions(
    string Image,
    string Network,
    string ProxyUrl,
    string HarnessHostPath,
    string Model,
    int MaxTurns,
    decimal MaxBudgetUsd,
    long MemoryBytes,
    double Cpus,
    TimeSpan Timeout);
