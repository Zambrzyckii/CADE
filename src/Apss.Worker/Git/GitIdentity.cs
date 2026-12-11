using LibGit2Sharp;

namespace Apss.Worker.Git;

public static class GitIdentity
{
    public static Signature Read(string repositoryPath, DateTimeOffset when)
    {
        using var repo = new Repository(repositoryPath);
        return repo.Config.BuildSignature(when)
            ?? throw new InvalidOperationException("git user.name and user.email must be set");
    }
}
