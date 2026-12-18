using Cade.Adapters.GitHub;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub;

public sealed class GitHubOptionsTests
{
    [Fact]
    public void Every_broken_rule_is_reported()
    {
        var options = new GitHubOptions { CloneUrlTemplate = "https://github.com/x.git", ApiBaseUrl = "http://api.github.com/" };

        var result = new GitHubOptionsValidator().Validate(Options.DefaultName, options);

        Assert.Equal(
            [
                "Cade:GitHub:CloneUrlTemplate must contain {0}.",
                "Cade:GitHub:ApiBaseUrl must be an absolute https URL.",
            ],
            result.Failures);
    }
}
