using LibGit2Sharp;

namespace Apss.Tests.Support;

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

    public void CreateBranch(string name)
    {
        using var repo = new Repository(_dir.Path);
        repo.CreateBranch(name);
    }

    public void Dispose() => _dir.Dispose();
}
