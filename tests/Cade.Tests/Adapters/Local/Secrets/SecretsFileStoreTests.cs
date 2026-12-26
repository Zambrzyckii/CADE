using System.Runtime.Versioning;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Secrets;
using Cade.Domain.Errors;

namespace Cade.Tests.Adapters.Local.Secrets;

[SupportedOSPlatform("linux")]
public sealed class SecretsFileStoreTests : IDisposable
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

    private static SecretsFileStore StoreFor(string path) =>
        new(path, [new(ClaudeCodeSecretKeys.OAuthToken), new(GitHubSecretKeys.Token)]);

    private static string Mirrors(string step, string expected, string found) =>
        $"Step '{step}' of read_secret in scripts/lib/secrets.sh mirrors this rule of SecretsFileParser and SecretsFileStore, "
        + $"so change both together. Expected {expected}, found {found}.";

    [Fact]
    public void Loads_both_tokens_skipping_comments_and_blank_lines()
    {
        var path = Write("""
            # owner tokens

            CLAUDE_CODE_OAUTH_TOKEN = "claude-value"
            CADE_GITHUB_TOKEN=github=value
            """);

        var secrets = StoreFor(path).Read();

        const string step = "skips empty lines, comment lines and lines without =, splits the line at the first =";
        var claude = secrets.Get(ClaudeCodeSecretKeys.OAuthToken).Value;
        var github = secrets.Get(GitHubSecretKeys.Token).Value;
        Assert.True(claude == "claude-value", Mirrors(step, "claude-value", claude));
        Assert.True(github == "github=value", Mirrors(step, "github=value", github));
    }

    [Fact]
    public void Unreadable_secrets_file_is_invalid_input()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=a\nCADE_GITHUB_TOKEN=b\n", UnixFileMode.None);

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        Assert.StartsWith($"Secrets file '{path}' cannot be read: ", ex.Message);
        Assert.DoesNotContain("..", ex.Message);
    }

    [Fact]
    public void Missing_file_names_the_path()
    {
        var path = Path.Combine(_dir.Path, "absent.env");

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void File_readable_by_others_is_rejected()
    {
        var path = Write(
            "CLAUDE_CODE_OAUTH_TOKEN=a\nCADE_GITHUB_TOKEN=b\n",
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        Assert.Contains("chmod 600", ex.Message);
        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void Missing_key_names_the_key_and_not_the_other_value()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=tok-abc\n");

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        const string step = "returns 1 when the key is missing or its value is empty";
        Assert.True(ex.Message.Contains("CADE_GITHUB_TOKEN"), Mirrors(step, "the key name in the message", ex.Message));
        Assert.False(ex.Message.Contains("tok-abc"), Mirrors(step, "no value in the message", ex.Message));
    }

    [Fact]
    public void Only_registered_keys_are_loaded()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=a\nCADE_GITHUB_TOKEN=b\nOTHER_KEY=c\n");

        var secrets = StoreFor(path).Read();

        Assert.Equal([ClaudeCodeSecretKeys.OAuthToken, GitHubSecretKeys.Token], secrets.All.Select(secret => secret.Key));
    }

    [Fact]
    public void Spaces_and_quotes_around_values_are_removed()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN = \"v\"\nCADE_GITHUB_TOKEN=  w  \n");

        var secrets = StoreFor(path).Read();

        const string step = "trims both sides and removes one pair of surrounding double quotes";
        var claude = secrets.Get(ClaudeCodeSecretKeys.OAuthToken).Value;
        var github = secrets.Get(GitHubSecretKeys.Token).Value;
        Assert.True(claude == "v", Mirrors(step, "v", claude));
        Assert.True(github == "w", Mirrors(step, "w", github));
    }

    [Fact]
    public void Line_without_equals_is_skipped()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=claude-value\nCADE_GITHUB_TOKEN=github-value\nCADE_GITHUB_TOKEN\n");

        var secrets = StoreFor(path).Read();

        const string step = "skips lines without =";
        var claude = secrets.Get(ClaudeCodeSecretKeys.OAuthToken).Value;
        var github = secrets.Get(GitHubSecretKeys.Token).Value;
        Assert.True(claude == "claude-value", Mirrors(step, "claude-value", claude));
        Assert.True(github == "github-value", Mirrors(step, "github-value", github));
    }

    [Fact]
    public void Empty_value_counts_as_missing()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=claude-value\nCADE_GITHUB_TOKEN=\n");

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        const string step = "counts an empty value as missing";
        Assert.True(ex.Message.Contains("CADE_GITHUB_TOKEN"), Mirrors(step, "the key name in the message", ex.Message));
        Assert.False(ex.Message.Contains("claude-value"), Mirrors(step, "no value in the message", ex.Message));
    }

    [Fact]
    public void Mode_700_is_accepted()
    {
        var path = Write(
            "CLAUDE_CODE_OAUTH_TOKEN=a\nCADE_GITHUB_TOKEN=b\n",
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var secrets = StoreFor(path).Read();

        Assert.Equal(2, secrets.All.Count);
    }

    [Fact]
    public void Repeated_key_is_rejected()
    {
        var path = Write("CLAUDE_CODE_OAUTH_TOKEN=a\nCADE_GITHUB_TOKEN=b\nCADE_GITHUB_TOKEN=c\n");

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        Assert.Equal($"Secrets file '{path}' sets CADE_GITHUB_TOKEN more than once.", ex.Message);
    }

    [Fact]
    public void Repeated_unregistered_key_is_reported_by_line_numbers()
    {
        var path = Write("A_KEY=1\n# note\nA_KEY=2\nCLAUDE_CODE_OAUTH_TOKEN=a\nCADE_GITHUB_TOKEN=b\n");

        var ex = Assert.Throws<InvalidInputException>(() => StoreFor(path).Read());

        Assert.Equal($"Secrets file '{path}' sets the same key on lines 1 and 3.", ex.Message);
        Assert.DoesNotContain("A_KEY", ex.Message);
    }
}
