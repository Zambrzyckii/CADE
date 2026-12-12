using Cade.Adapters.Local.Storage;
using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using LibGit2Sharp;

namespace Cade.Adapters.Local.Workspaces;

internal sealed class RepositoryMirror(StorageLayout layout)
{
    private const string RemoteName = "origin";
    private const string Refspec = "+refs/heads/*:refs/heads/*";

    public string EnsureUpToDate(RemoteUrl cloneUrl, RepositoryId repository, CancellationToken ct)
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

        var options = new FetchOptions { Prune = true, OnTransferProgress = _ => !ct.IsCancellationRequested };
        try
        {
            Commands.Fetch(repo, RemoteName, [Refspec], options, null);
        }
        catch (UserCancelledException) when (ct.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw;
        }

        return path;
    }
}
