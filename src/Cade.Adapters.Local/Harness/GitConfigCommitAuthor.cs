using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using LibGit2Sharp;

namespace Cade.Adapters.Local.Harness;

internal sealed class GitConfigCommitAuthor(HarnessLayout layout) : ICommitAuthorSource
{
    public CommitAuthor Read()
    {
        var gitDirectory = Repository.Discover(layout.Root)
            ?? throw new InvalidInputException($"'{layout.Root}' is not inside a git repository.");

        using var repo = new Repository(gitDirectory);
        var signature = repo.Config.BuildSignature(DateTimeOffset.UnixEpoch)
            ?? throw new InvalidInputException("git user.name and user.email must be set");
        return new CommitAuthor(signature.Name, signature.Email);
    }
}
