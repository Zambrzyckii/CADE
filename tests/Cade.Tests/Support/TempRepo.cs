using System.Text;
using LibGit2Sharp;

namespace Cade.Tests.Support;

public sealed class TempRepo : IDisposable
{
    private static readonly Signature Author = new("Test", "test@example.invalid", DateTimeOffset.UtcNow);

    private readonly TempDir _dir = new();

    private TempRepo(bool bare)
    {
        Repository.Init(_dir.Path, bare);
        using var repo = new Repository(_dir.Path);
        repo.Refs.Add("HEAD", "refs/heads/main", allowOverwrite: true);
    }

    public string Path => _dir.Path;

    public static TempRepo Create(bool bare = false)
    {
        var repo = new TempRepo(bare);
        if (!bare)
        {
            repo.Commit("README.md", "initial", "Initial commit");
        }

        return repo;
    }

    public string Commit(string file, string content, string message)
    {
        using var repo = new Repository(_dir.Path);
        var fullPath = System.IO.Path.Combine(_dir.Path, file);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        Commands.Stage(repo, file);
        return repo.Commit(message, Author, Author).Sha;
    }

    /// <summary>
    /// Adds a commit on top of the branch tip, or on top of main when the branch does not exist, and leaves the work tree alone.
    /// With from the branch starts at that commit instead.
    /// </summary>
    public string CommitToBranch(string branch, string file, string content, string message, string? from = null)
    {
        using var repo = new Repository(_dir.Path);
        var parent = repo.Lookup<Commit>(from ?? repo.Branches[branch]?.Tip.Sha ?? repo.Branches["main"].Tip.Sha);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var tree = TreeDefinition.From(parent.Tree);
        tree.Add(file, repo.ObjectDatabase.CreateBlob(stream), Mode.NonExecutableFile);
        var commit = repo.ObjectDatabase.CreateCommit(
            Author, Author, message, repo.ObjectDatabase.CreateTree(tree), [parent], false);
        repo.Refs.Add("refs/heads/" + branch, commit.Id, allowOverwrite: true);
        return commit.Sha;
    }

    public string BranchTip(string branch)
    {
        using var repo = new Repository(_dir.Path);
        return repo.Branches[branch].Tip.Sha;
    }

    public void CreateBranch(string name)
    {
        using var repo = new Repository(_dir.Path);
        repo.CreateBranch(name);
    }

    public void Dispose() => _dir.Dispose();
}
