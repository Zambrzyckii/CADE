using Cade.Adapters.Local.Storage;
using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using LibGit2Sharp;

namespace Cade.Adapters.Local.Workspaces;

internal sealed class RepositoryMirror(StorageLayout layout)
{
    private const string RemoteName = "origin";
    private const string Refspec = "+refs/heads/*:refs/heads/*";

    public string EnsureUpToDate(RemoteUrl cloneUrl, RepositoryId repository)
    {
        var path = layout.MirrorFor(repository);
        if (!Repository.IsValid(path))
        {
            Directory.CreateDirectory(path);
            Repository.Init(path, isBare: true);
        }

        using var repo = new Repository(path);
        if (repo.Network.Remotes[RemoteName] is null)
        {
            repo.Network.Remotes.Add(RemoteName, cloneUrl.Value, Refspec);
        }

        Commands.Fetch(repo, RemoteName, [Refspec], new FetchOptions { Prune = true }, null);
        return path;
    }
}
