using Apss.Worker.Config;

namespace Apss.Tests.Config;

public sealed class ApssPathsTests
{
    private static ApssPaths Resolve(ApssOptions options, Dictionary<string, string?> environment) =>
        ApssPaths.Resolve(options, environment, "/repo");

    [Fact]
    public void Defaults_come_from_HOME()
    {
        var paths = Resolve(new ApssOptions(), new() { ["HOME"] = "/h" });

        Assert.Equal("/h/.local/share/apss", paths.DataRoot);
        Assert.Equal("/h/.config/apss/secrets.env", paths.SecretsFile);
        Assert.Equal("/h/.local/share/apss/mirrors", paths.Mirrors);
        Assert.Equal("/h/.local/share/apss/workspaces", paths.Workspaces);
        Assert.Equal("/h/.local/share/apss/runs", paths.Runs);
    }

    [Fact]
    public void XDG_variables_win_over_HOME()
    {
        var paths = Resolve(
            new ApssOptions(),
            new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/d/apss", paths.DataRoot);
        Assert.Equal("/c/apss/secrets.env", paths.SecretsFile);
    }

    [Fact]
    public void Explicit_options_win_over_environment()
    {
        var options = new ApssOptions { DataRoot = "/data", SecretsFile = "/etc/secrets.env" };

        var paths = Resolve(options, new() { ["HOME"] = "/h", ["XDG_DATA_HOME"] = "/d", ["XDG_CONFIG_HOME"] = "/c" });

        Assert.Equal("/data", paths.DataRoot);
        Assert.Equal("/etc/secrets.env", paths.SecretsFile);
        Assert.Equal("/data/mirrors", paths.Mirrors);
    }

    [Fact]
    public void Relative_harness_path_is_resolved_against_current_directory()
    {
        var paths = Resolve(new ApssOptions { HarnessPath = "harness" }, new() { ["HOME"] = "/h" });

        Assert.Equal("/repo/harness", paths.HarnessPath);
    }
}
