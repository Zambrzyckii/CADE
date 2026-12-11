using Cade.Worker.Config;

namespace Cade.Tests.Config;

public sealed class CadePathsTests
{
    private static CadePaths Resolve(CadeOptions options, Dictionary<string, string?> environment) =>
        CadePaths.Resolve(options, environment, "/repo");

    [Fact]
    public void Defaults_come_from_HOME()
    {
        var paths = Resolve(new CadeOptions(), new() { ["HOME"] = "/h" });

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
            new CadeOptions(),
            new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/d/cade", paths.DataRoot);
        Assert.Equal("/c/cade/secrets.env", paths.SecretsFile);
    }

    [Fact]
    public void Explicit_options_win_over_environment()
    {
        var options = new CadeOptions { DataRoot = "/data", SecretsFile = "/etc/secrets.env" };

        var paths = Resolve(options, new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/data", paths.DataRoot);
        Assert.Equal("/etc/secrets.env", paths.SecretsFile);
        Assert.Equal("/data/mirrors", paths.Mirrors);
    }

    [Fact]
    public void Relative_harness_path_is_resolved_against_current_directory()
    {
        var paths = Resolve(new CadeOptions { HarnessPath = "harness" }, new() { ["HOME"] = "/h" });

        Assert.Equal("/repo/harness", paths.HarnessPath);
    }
}
