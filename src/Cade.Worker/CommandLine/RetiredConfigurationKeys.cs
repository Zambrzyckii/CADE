using Microsoft.Extensions.Configuration;

namespace Cade.Worker.CommandLine;

internal static class RetiredConfigurationKeys
{
    private static readonly (string Retired, string Current)[] Renamed =
    [
        ("Cade:Image", "Cade:Sandbox:Image"),
        ("Cade:MemoryBytes", "Cade:Sandbox:MemoryBytes"),
        ("Cade:Cpus", "Cade:Sandbox:Cpus"),
        ("Cade:Model", "Cade:Agent:Model"),
        ("Cade:MaxTurns", "Cade:Agent:MaxTurns"),
        ("Cade:MaxBudgetUsd", "Cade:Agent:MaxBudgetUsd"),
        ("Cade:TimeoutSeconds", "Cade:Agent:TimeoutSeconds"),
        ("Cade:Network", "Cade:Docker:Network"),
        ("Cade:ProxyUrl", "Cade:Docker:ProxyUrl"),
        ("Cade:DataRoot", "Cade:Storage:DataRoot"),
        ("Cade:SecretsFile", "Cade:Storage:SecretsFile"),
        ("Cade:HarnessPath", "Cade:Harness:Path"),
        ("Cade:CloneUrlTemplate", "Cade:GitHub:CloneUrlTemplate"),
    ];

    public static IReadOnlyList<string> FindIn(IConfiguration configuration) =>
        [.. Renamed
            .Where(key => configuration[key.Retired] is not null)
            .Select(key => $"configuration key '{key.Retired}' was renamed to '{key.Current}', set {key.Current.Replace(":", "__")} instead.")];
}
