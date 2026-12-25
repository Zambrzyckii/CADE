using System.Runtime.Versioning;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Storage;

internal sealed class StorageLayout
{
    private const string GitDirsFolder = "gitdirs";
    private const string KeptFolder = "kept";
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode GroupAndOthers = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    private StorageLayout(string dataRoot, string secretsFile, string postgresEnvFile)
    {
        DataRoot = dataRoot;
        SecretsFile = secretsFile;
        PostgresEnvFile = postgresEnvFile;
        Mirrors = Path.Combine(dataRoot, "mirrors");
        Workspaces = Path.Combine(dataRoot, "workspaces");
        Runs = Path.Combine(dataRoot, "runs");
        GitDirs = Path.Combine(dataRoot, GitDirsFolder);
        Archives = Path.Combine(dataRoot, KeptFolder);
    }

    public string DataRoot { get; }

    public string SecretsFile { get; }

    public string PostgresEnvFile { get; }

    public string Mirrors { get; }

    public string Workspaces { get; }

    public string Runs { get; }

    public string GitDirs { get; }

    public string Archives { get; }

    /// <summary>
    /// The one place that decides whether the platform has Unix file modes.
    /// The guard attribute lets the analyzer accept the file mode calls that sit behind this check.
    /// </summary>
    [UnsupportedOSPlatformGuard("windows")]
    internal static bool HasUnixFileModes => !OperatingSystem.IsWindows();

    public string WorkspaceFor(RunId run) => Path.Combine(Workspaces, run.Value);

    public string GitDirFor(WorkspaceLocation workspace) => Path.Combine(GitDirs, FolderNameOf(workspace) + ".git");

    public string ArchiveFor(WorkspaceLocation workspace) => Path.Combine(Archives, FolderNameOf(workspace) + ".tar");

    public string MirrorFor(RepositoryId repository) => Path.Combine(Mirrors, repository.Owner, repository.Name + ".git");

    public void EnsureDataRoot()
    {
        if (!HasUnixFileModes)
        {
            Directory.CreateDirectory(DataRoot);
            return;
        }

        if (!Directory.Exists(DataRoot))
        {
            if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(DataRoot)) is { Length: > 0 } parent)
            {
                Directory.CreateDirectory(parent);
            }

            Directory.CreateDirectory(DataRoot, OwnerOnly);
        }
        else if ((File.GetUnixFileMode(DataRoot) & GroupAndOthers) != 0)
        {
            File.SetUnixFileMode(DataRoot, OwnerOnly);
        }
    }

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

    private string FolderNameOf(WorkspaceLocation workspace)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspace.Value));
        var parent = Path.GetDirectoryName(full);
        var name = Path.GetFileName(full);
        return name.Length > 0 && parent == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Workspaces))
            ? name
            : throw new UntrustedWorkspaceException($"'{workspace.Value}' is not a direct child of '{Workspaces}'.");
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
