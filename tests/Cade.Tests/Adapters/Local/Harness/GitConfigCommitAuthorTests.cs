using Cade.Adapters.Local.Harness;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class GitConfigCommitAuthorTests
{
    [Fact]
    public void Reads_identity_from_repository_config()
    {
        using var source = TempRepo.Create();
        using (var repo = new Repository(source.Path))
        {
            repo.Config.Set("user.name", "Owner Name", ConfigurationLevel.Local);
            repo.Config.Set("user.email", "owner@example.invalid", ConfigurationLevel.Local);
        }

        var author = new GitConfigCommitAuthor(new HarnessLayout(source.Path, new ProjectRouter(source.Path))).Read();

        Assert.Equal("Owner Name", author.Name);
        Assert.Equal("owner@example.invalid", author.Email);
    }
}
