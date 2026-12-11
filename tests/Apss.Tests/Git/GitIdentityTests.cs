using Apss.Worker.Git;
using LibGit2Sharp;

namespace Apss.Tests.Git;

public sealed class GitIdentityTests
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

        var signature = GitIdentity.Read(source.Path, DateTimeOffset.UtcNow);

        Assert.Equal("Owner Name", signature.Name);
        Assert.Equal("owner@example.invalid", signature.Email);
    }
}
