using System.Runtime.Versioning;
using Apss.Worker.Config;

namespace Apss.Tests.Config;

[SupportedOSPlatform("linux")]
public sealed class SecretsFileTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Write(string content, UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite)
    {
        var path = Path.Combine(_dir.Path, "secrets.env");
        File.WriteAllText(path, content);
        File.SetUnixFileMode(path, mode);
        return path;
    }

    [Fact]
    public void Loads_both_tokens_skipping_comments_and_blank_lines()
    {
        var path = Write("""
            # owner tokens

            CLAUDE_CODE_OAUTH_TOKEN = "claude-value"
            APSS_GITHUB_TOKEN=github=value
            """);

        var secrets = SecretsFile.Load(path);

        Assert.Equal("claude-value", secrets.ClaudeOAuthToken);
        Assert.Equal("github=value", secrets.GitHubToken);
    }

    [Fact]
    public void Missing_file_names_the_path()
    {
        var path = Path.Combine(_dir.Path, "absent.env");

        var ex = Assert.Throws<InvalidOperationException>(() => SecretsFile.Load(path));

        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void File_readable_by_others_is_rejected()
    {
        var path = Write(
            "CLAUDE_CODE_OAUTH_TOKEN=a\nAPSS_GITHUB_TOKEN=b\n",
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        var ex = Assert.Throws<InvalidOperationException>(() => SecretsFile.Load(path));

        Assert.Contains("chmod 600", ex.Message);
        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void Missing_key_names_the_key_and_not_the_other_value()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=tok-abc\n");

        var ex = Assert.Throws<InvalidOperationException>(() => SecretsFile.Load(path));

        Assert.Contains("APSS_GITHUB_TOKEN", ex.Message);
        Assert.DoesNotContain("tok-abc", ex.Message);
    }

    [Fact]
    public void ToString_hides_the_values()
    {
        var secrets = new Secrets("claude-value", "github-value");

        Assert.Equal("Secrets(***)", secrets.ToString());
    }
}
