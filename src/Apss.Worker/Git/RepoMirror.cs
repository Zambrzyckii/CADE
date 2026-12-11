using LibGit2Sharp;

namespace Apss.Worker.Git;

public sealed class RepoMirror(string mirrorsRoot)
{
    private const string RemoteName = "origin";
    private const string Refspec = "+refs/heads/*:refs/heads/*";

    public string EnsureUpToDate(string cloneUrl, string ownerAndName)
    {
        var path = Path.Combine(mirrorsRoot, ownerAndName + ".git");
        if (!Repository.IsValid(path))
        {
            Directory.CreateDirectory(path);
            Repository.Init(path, isBare: true);
        }

        using var repo = new Repository(path);
        if (repo.Network.Remotes[RemoteName] is null)
        {
            repo.Network.Remotes.Add(RemoteName, cloneUrl, Refspec);
        }

        Commands.Fetch(repo, RemoteName, [Refspec], new FetchOptions { Prune = true }, null);
        return path;
    }
}
