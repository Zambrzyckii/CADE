using Microsoft.Extensions.Configuration;

namespace Cade.Worker.Hosting;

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
        ("Cade:ProxyUrl", "Cade:Docker:ProxyUrl"),
        ("Cade:DataRoot", "Cade:Storage:DataRoot"),
        ("Cade:SecretsFile", "Cade:Storage:SecretsFile"),
        ("Cade:HarnessPath", "Cade:Harness:Path"),
        ("Cade:CloneUrlTemplate", "Cade:GitHub:CloneUrlTemplate"),
        ("Cade:Queue:ReaperSeconds", "Cade:Queue:ReaperPollSeconds"),
    ];

    private static readonly (string Key, string Reason)[] Removed =
    [
        ("Cade:Network", "every run gets its own network"),
        ("Cade:Docker:Network", "every run gets its own network"),
    ];

    public static IReadOnlyList<string> FindIn(IConfiguration configuration) =>
        [.. Renamed
            .Where(key => configuration[key.Retired] is not null)
            .Select(key =>
                $"configuration key '{key.Retired}' was renamed to '{key.Current}', "
                + $"set {key.Current.Replace(":", "__")} instead."),
        .. Removed
            .Where(key => configuration[key.Key] is not null)
            .Select(key =>
                $"configuration key '{key.Key}' is no longer used, {key.Reason}. Remove {key.Key.Replace(":", "__")}.")];
}
