namespace Cade.Worker.Agent;

public sealed record AgentRunnerOptions(
    string Image,
    string HarnessHostPath,
    string Model,
    int MaxTurns,
    decimal MaxBudgetUsd,
    long MemoryBytes,
    double Cpus,
    TimeSpan Timeout);
