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

    public static string? FindIn(IConfiguration configuration)
    {
        foreach (var (retired, current) in Renamed)
        {
            if (configuration[retired] is not null)
            {
                return $"configuration key '{retired}' was renamed to '{current}', set {current.Replace(":", "__")} instead.";
            }
        }

        return null;
    }
}
