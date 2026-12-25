namespace Cade.Tests.Architecture.Readability;

internal static class ReadableProjects
{
    /// <summary>Project folders relative to the root of the repository.</summary>
    public static IReadOnlyList<string> Finished { get; } =
    [
        "src/Cade.Adapters.Postgres", "src/Cade.Panel", "src/Cade.Domain", "src/Cade.Application",
        "src/Cade.Adapters.Local", "src/Cade.Worker",
        "src/Cade.Adapters.ClaudeCode", "src/Cade.Adapters.Docker", "src/Cade.Adapters.GitHub", "src/Cade.Adapters.Kafka",
        "src/Cade.Adapters.OpenTelemetry",
        "tests/Cade.Tests",
    ];
}
