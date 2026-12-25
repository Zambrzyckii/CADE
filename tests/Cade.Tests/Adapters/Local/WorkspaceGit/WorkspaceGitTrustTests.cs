using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local.WorkspaceGit;

public sealed class WorkspaceGitTrustTests : IDisposable
{
    private static readonly string[] Violations =
    [
        "core_worktree",
        "git_file",
        "symlinked_git_directory",
        "alternates",
        "commondir",
        "symlink_inside_git",
    ];

    private static readonly CommitAuthor Author = new("Owner", "owner@example.invalid");

    private static readonly DateTimeOffset When = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] GitDirectoryFiles = ["HEAD", "packed-refs"];

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempRepo _other = TempRepo.Create();
    private readonly TempRepo _remote = TempRepo.Create(bare: true);
    private readonly TempDir _data = new();
    private readonly TempDir _elsewhere = new();
    private readonly StorageLayout _layout;
    private readonly LibGit2WorkspaceGit _git;
    private readonly Workspace _workspace;

    public WorkspaceGitTrustTests()
    {
        _layout = TestStorage.Under(_data.Path);
        _git = new LibGit2WorkspaceGit(_layout);
        _workspace = TestStorage.CreateWorkspace(_data.Path, _source.Path);
    }

    public static TheoryData<string> Cases => [.. Violations];

    public void Dispose()
    {
        _elsewhere.Dispose();
        _data.Dispose();
        _remote.Dispose();
        _other.Dispose();
        _source.Dispose();
    }

    private string WorkspaceGitPath => Path.Combine(_workspace.Location.Value, ".git");

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Agent_git_tampering_never_reaches_the_commit_or_the_push(string violation)
    {
        File.WriteAllText(Path.Combine(_workspace.Location.Value, "a.txt"), "test-claude-token");
        Apply(violation);
        var before = RefsSnapshot();

        var commit = _git.CommitChanges(_workspace, TaskTitle.Parse("Add first file"), Author, When);

        Assert.NotNull(commit);
        using (var repo = new Repository(_layout.GitDirFor(_workspace.Location)))
        {
            var made = repo.Lookup<Commit>(commit.Value);
            Assert.Equal([_workspace.BaseCommit.Value], made.Parents.Select(p => p.Sha));
            Assert.NotNull(made.Tree["a.txt"]);
        }

        Assert.Equal(
            "token",
            _git.FindSecret(_workspace, commit, [new SecretNeedle("token", "test-claude-token")])?.Label);
        await _git.PushBranchAsync(
            _workspace, commit, new RemoteTarget(RemoteUrl.Parse(_remote.Path), null), PushMode.Force, CancellationToken.None);

        using var remote = new Repository(_remote.Path);
        Assert.Equal(commit.Value, remote.Refs["refs/heads/agent/t1"].TargetIdentifier);
        Assert.Equal(before, RefsSnapshot());
    }

    private void Apply(string violation)
    {
        switch (violation)
        {
            case "core_worktree":
                using (var repo = new Repository(_workspace.Location.Value))
                {
                    repo.Config.Set("core.worktree", _elsewhere.Path);
                }

                break;
            case "git_file":
                Directory.Delete(WorkspaceGitPath, recursive: true);
                File.WriteAllText(WorkspaceGitPath, $"gitdir: {Path.Combine(_other.Path, ".git")}\n");
                break;
            case "symlinked_git_directory":
                var moved = Path.Combine(_elsewhere.Path, ".git");
                Directory.Move(WorkspaceGitPath, moved);
                Directory.CreateSymbolicLink(WorkspaceGitPath, moved);
                break;
            case "alternates":
                File.WriteAllText(
                    Path.Combine(WorkspaceGitPath, "objects", "info", "alternates"),
                    Path.Combine(_other.Path, ".git", "objects") + "\n");
                break;
            case "commondir":
                File.WriteAllText(
                    Path.Combine(WorkspaceGitPath, "commondir"),
                    Path.GetRelativePath(WorkspaceGitPath, Path.Combine(_other.Path, ".git")) + "\n");
                break;
            case "symlink_inside_git":
                var objectsPath = Path.Combine(WorkspaceGitPath, "objects");
                Directory.Delete(objectsPath, recursive: true);
                Directory.CreateSymbolicLink(objectsPath, Path.Combine(_other.Path, ".git", "objects"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(violation), violation, "Unknown violation.");
        }
    }

    private string RefsSnapshot() => string.Join(
        "\n",
        new[] { WorkspaceGitPath, Path.Combine(_other.Path, ".git"), Path.Combine(_elsewhere.Path, ".git") }
            .Where(Directory.Exists)
            .SelectMany(gitDirectory => RefFiles(gitDirectory).Order(StringComparer.Ordinal)
                .Select(file => $"{file}={File.ReadAllText(file)}")));

    private static IEnumerable<string> RefFiles(string gitDirectory)
    {
        var refs = Path.Combine(gitDirectory, "refs");
        var files = Directory.Exists(refs)
            ? Directory.EnumerateFiles(refs, "*", SearchOption.AllDirectories)
            : [];
        return files.Concat(GitDirectoryFiles.Select(name => Path.Combine(gitDirectory, name)).Where(File.Exists));
    }
}
