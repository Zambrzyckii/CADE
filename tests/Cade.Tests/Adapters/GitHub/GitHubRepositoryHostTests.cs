using Cade.Adapters.GitHub;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub;

public sealed class GitHubRepositoryHostTests
{
    private const string Token = "test-github-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, Token)]);

    private readonly GitHubRepositoryHost _host = new(Options.Create(new GitHubOptions()));

    [Fact]
    public void Clone_url_follows_the_template()
    {
        Assert.Equal("https://github.com/test/sample.git", _host.CloneUrl(Repository).Value);
    }

    [Fact]
    public void Push_target_uses_the_owner_and_the_token()
    {
        var target = _host.PushTarget(Repository, Secrets);

        Assert.Equal("https://github.com/test/sample.git", target.Url.Value);
        Assert.NotNull(target.Credentials);
        Assert.Equal("test", target.Credentials.Username);
        Assert.Equal(Token, target.Credentials.Password.Value);
    }

    [Fact]
    public void Push_target_text_hides_the_token()
    {
        var text = _host.PushTarget(Repository, Secrets).ToString();

        Assert.DoesNotContain(Token, text);
    }
}
