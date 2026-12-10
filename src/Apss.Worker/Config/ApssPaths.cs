namespace Apss.Worker.Config;

public sealed record ApssPaths(string DataRoot, string SecretsFile, string HarnessPath)
{
    public string Mirrors { get; } = Path.Combine(DataRoot, "mirrors");
    public string Workspaces { get; } = Path.Combine(DataRoot, "workspaces");
    public string Runs { get; } = Path.Combine(DataRoot, "runs");

    public static ApssPaths Resolve(ApssOptions options, IReadOnlyDictionary<string, string?> environment, string currentDirectory)
    {
        var dataRoot = options.DataRoot.Length > 0
            ? options.DataRoot
            : Path.Combine(Base(environment, "XDG_DATA_HOME", ".local/share"), "apss");
        var secretsFile = options.SecretsFile.Length > 0
            ? options.SecretsFile
            : Path.Combine(Base(environment, "XDG_CONFIG_HOME", ".config"), "apss", "secrets.env");
        var harnessPath = Path.GetFullPath(options.HarnessPath, currentDirectory);
        return new ApssPaths(dataRoot, secretsFile, harnessPath);
    }

    private static string Base(IReadOnlyDictionary<string, string?> environment, string xdgVariable, string homeRelative)
    {
        if (Get(environment, xdgVariable) is { } xdg)
        {
            return xdg;
        }

        var home = Get(environment, "HOME")
            ?? throw new InvalidOperationException($"Neither {xdgVariable} nor HOME is set, so the default path cannot be resolved.");
        return Path.Combine(home, homeRelative);
    }

    private static string? Get(IReadOnlyDictionary<string, string?> environment, string key) =>
        environment.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value) ? value : null;
}
