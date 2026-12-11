using LibGit2Sharp;

namespace Apss.Worker.Git;

public sealed record HarnessSnapshot(string RepoCommit, bool RepoDirty, string HarnessTree, bool HarnessDirty)
{
    public static HarnessSnapshot Take(string harnessPath)
    {
        var fullPath = Path.GetFullPath(harnessPath);
        var gitDirectory = Repository.Discover(fullPath)
            ?? throw new InvalidOperationException($"'{fullPath}' is not inside a git repository.");

        using var repo = new Repository(gitDirectory);
        var relative = Path.GetRelativePath(repo.Info.WorkingDirectory, fullPath).Replace(Path.DirectorySeparatorChar, '/');
        var tip = repo.Head.Tip
            ?? throw new InvalidOperationException("The repository has no commits.");
        var harnessTree = tip[relative]?.Target.Sha
            ?? throw new InvalidOperationException($"'{relative}' is not committed at HEAD.");

        var repoDirty = repo.RetrieveStatus(new StatusOptions()).IsDirty;
        var harnessDirty = repo.RetrieveStatus(new StatusOptions { PathSpec = [relative] }).IsDirty;
        return new HarnessSnapshot(tip.Sha, repoDirty, harnessTree, harnessDirty);
    }
}
