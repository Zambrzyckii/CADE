using System.Runtime.Versioning;
using Cade.Adapters.Local.Storage;
using Cade.Domain.Errors;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Adapters.Local.Storage;

public sealed class StorageLayoutTests
{
    private static StorageLayout Resolve(StorageOptions options, Dictionary<string, string?> environment) =>
        StorageLayout.Resolve(options, environment);

    [Fact]
    public void Defaults_come_from_HOME()
    {
        var paths = Resolve(new StorageOptions(), new() { ["HOME"] = "/h" });

        Assert.Equal("/h/.local/share/cade", paths.DataRoot);
        Assert.Equal("/h/.config/cade/secrets.env", paths.SecretsFile);
        Assert.Equal("/h/.local/share/cade/mirrors", paths.Mirrors);
        Assert.Equal("/h/.local/share/cade/workspaces", paths.Workspaces);
        Assert.Equal("/h/.local/share/cade/runs", paths.Runs);
    }

    [Fact]
    public void XDG_variables_win_over_HOME()
    {
        var paths = Resolve(
            new StorageOptions(),
            new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/d/cade", paths.DataRoot);
        Assert.Equal("/c/cade/secrets.env", paths.SecretsFile);
    }

    [Fact]
    public void Explicit_options_win_over_environment()
    {
        var options = new StorageOptions { DataRoot = "/data", SecretsFile = "/etc/secrets.env" };

        var paths = Resolve(options, new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/data", paths.DataRoot);
        Assert.Equal("/etc/secrets.env", paths.SecretsFile);
        Assert.Equal("/data/mirrors", paths.Mirrors);
    }

    [Fact]
    public void Missing_HOME_without_XDG_variables_is_invalid_input()
    {
        var error = Assert.Throws<InvalidInputException>(() => Resolve(new StorageOptions(), new()));

        Assert.Equal("Neither XDG_DATA_HOME nor HOME is set, so the default path cannot be resolved.", error.Message);
    }

    [Fact]
    public void Postgres_env_file_defaults_to_the_config_directory()
    {
        var paths = Resolve(new StorageOptions(), new() { ["HOME"] = "/h" });

        Assert.Equal("/h/.config/cade/postgres.env", paths.PostgresEnvFile);
    }

    [Fact]
    public void Postgres_env_file_follows_XDG_CONFIG_HOME()
    {
        var paths = Resolve(new StorageOptions(), new() { ["HOME"] = "/h", ["XDG_CONFIG_HOME"] = "/x" });

        Assert.Equal("/x/cade/postgres.env", paths.PostgresEnvFile);
    }

    [Fact]
    public void Configured_postgres_env_file_wins()
    {
        var options = new StorageOptions { PostgresEnvFile = "/etc/postgres.env" };

        var paths = Resolve(options, new() { ["HOME"] = "/h", ["XDG_CONFIG_HOME"] = "/x" });

        Assert.Equal("/etc/postgres.env", paths.PostgresEnvFile);
    }

    [Fact]
    public void Git_directories_and_archives_live_under_the_data_root()
    {
        var paths = Resolve(new StorageOptions { DataRoot = "/data" }, new() { ["HOME"] = "/h" });

        Assert.Equal("/data/gitdirs", paths.GitDirs);
        Assert.Equal("/data/kept", paths.Archives);
        var workspace = WorkspaceLocation.Parse("/data/workspaces/t1-20261210080910");
        Assert.Equal("/data/gitdirs/t1-20261210080910.git", paths.GitDirFor(workspace));
    }

    [Theory]
    [InlineData("/data/other/t1")]
    [InlineData("/data/workspaces/t1/nested")]
    [InlineData("/data/workspaces/../gitdirs/t1")]
    [InlineData("/data/workspaces")]
    [InlineData("/data/workspaces/")]
    public void Git_directory_of_a_location_that_is_not_a_workspace_folder_is_refused(string location)
    {
        var paths = Resolve(new StorageOptions { DataRoot = "/data" }, new() { ["HOME"] = "/h" });

        Assert.Throws<UntrustedWorkspaceException>(() => paths.GitDirFor(WorkspaceLocation.Parse(location)));
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void Data_root_is_created_with_mode_700()
    {
        using var parent = new TempDir();
        var root = Path.Combine(parent.Path, "cade");

        TestStorage.Under(root).EnsureDataRoot();

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(root));
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void Existing_wider_data_root_is_set_to_700()
    {
        using var parent = new TempDir();
        var root = Path.Combine(parent.Path, "cade");
        Directory.CreateDirectory(root);
        File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);

        TestStorage.Under(root).EnsureDataRoot();

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(root));
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void Narrower_data_root_is_left_alone()
    {
        using var parent = new TempDir();
        var root = Path.Combine(parent.Path, "cade");
        Directory.CreateDirectory(root);
        File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        TestStorage.Under(root).EnsureDataRoot();

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(root));
        File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
