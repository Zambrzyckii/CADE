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
    public void XDG_variables_win_over_HOME()
    {
        var paths = Resolve(
            new StorageOptions(),
            new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/d/cade", paths.DataRoot);
        Assert.Equal("/c/cade/secrets.env", paths.SecretsFile);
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
