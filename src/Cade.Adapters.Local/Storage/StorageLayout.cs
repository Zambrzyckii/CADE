using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Storage;

internal sealed class StorageLayout
{
    private StorageLayout(string dataRoot, string secretsFile, string postgresEnvFile)
    {
        DataRoot = dataRoot;
        SecretsFile = secretsFile;
        PostgresEnvFile = postgresEnvFile;
        Mirrors = Path.Combine(dataRoot, "mirrors");
        Workspaces = Path.Combine(dataRoot, "workspaces");
        Runs = Path.Combine(dataRoot, "runs");
    }

    public string DataRoot { get; }

    public string SecretsFile { get; }

    public string PostgresEnvFile { get; }

    public string Mirrors { get; }

    public string Workspaces { get; }

    public string Runs { get; }

    public string WorkspaceFor(RunId run) => Path.Combine(Workspaces, run.Value);

    public string MirrorFor(RepositoryId repository) => Path.Combine(Mirrors, repository.Owner, repository.Name + ".git");

    public static StorageLayout Resolve(StorageOptions options, IReadOnlyDictionary<string, string?> environment)
    {
        var dataRoot = options.DataRoot.Length > 0
            ? options.DataRoot
            : Path.Combine(Base(environment, "XDG_DATA_HOME", ".local/share"), "cade");
        var secretsFile = options.SecretsFile.Length > 0
            ? options.SecretsFile
            : Path.Combine(Base(environment, "XDG_CONFIG_HOME", ".config"), "cade", "secrets.env");
        var postgresEnvFile = options.PostgresEnvFile.Length > 0
            ? options.PostgresEnvFile
            : Path.Combine(Base(environment, "XDG_CONFIG_HOME", ".config"), "cade", "postgres.env");
        return new StorageLayout(dataRoot, secretsFile, postgresEnvFile);
    }

    private static string Base(IReadOnlyDictionary<string, string?> environment, string xdgVariable, string homeRelative)
    {
        if (Get(environment, xdgVariable) is { } xdg)
        {
            return xdg;
        }

        var home = Get(environment, "HOME")
            ?? throw new InvalidInputException($"Neither {xdgVariable} nor HOME is set, so the default path cannot be resolved.");
        return Path.Combine(home, homeRelative);
    }

    private static string? Get(IReadOnlyDictionary<string, string?> environment, string key) =>
        environment.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value) ? value : null;
}
