using Apss.Worker.Delivery;
using Apss.Worker.Git;
using LibGit2Sharp;

namespace Apss.Tests.Delivery;

public sealed class WorkspaceCommitterTests : IDisposable
{
    private static readonly Signature Author =
        new("Owner", "owner@example.invalid", new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _mirrors = new();
    private readonly TempDir _workspaces = new();
    private readonly Workspace _workspace;

    public WorkspaceCommitterTests()
    {
        var mirrorPath = new RepoMirror(_mirrors.Path).EnsureUpToDate(_source.Path, "acme/widgets");
        _workspace = Workspaces.Create(mirrorPath, _workspaces.Path, "t1", "main", "r1");
    }

    public void Dispose()
    {
        _workspaces.Dispose();
        _mirrors.Dispose();
        _source.Dispose();
    }

    private string FullPath(string file) => Path.Combine(_workspace.Path, file);

    [Fact]
    public void All_changes_become_one_commit_by_the_given_author()
    {
        File.WriteAllText(FullPath("README.md"), "changed");
        File.WriteAllText(FullPath("new.txt"), "added");

        var sha = WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author);

        Assert.NotNull(sha);
        using var repo = new Repository(_workspace.Path);
        var head = repo.Head.Tip;
        Assert.Equal(sha, head.Sha);
        Assert.Equal([_workspace.BaseCommit], head.Parents.Select(p => p.Sha));
        Assert.Equal("owner@example.invalid", head.Author.Email);
        Assert.Equal("owner@example.invalid", head.Committer.Email);
        Assert.Equal("Do the task", head.Message.Trim());
        Assert.Equal("changed", ((Blob)head.Tree["README.md"].Target).GetContentText());
        Assert.Equal("added", ((Blob)head.Tree["new.txt"].Target).GetContentText());
    }

    [Fact]
    public void Agent_commits_are_folded_into_one_commit()
    {
        using (var repo = new Repository(_workspace.Path))
        {
            File.WriteAllText(FullPath("one.txt"), "1");
            Commands.Stage(repo, "one.txt");
            repo.Commit("first", Author, Author);
            File.WriteAllText(FullPath("two.txt"), "2");
            Commands.Stage(repo, "two.txt");
            repo.Commit("second", Author, Author);
        }

        var sha = WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author);

        Assert.NotNull(sha);
        using var check = new Repository(_workspace.Path);
        var head = check.Head.Tip;
        Assert.Equal([_workspace.BaseCommit], head.Parents.Select(p => p.Sha));
        Assert.NotNull(head.Tree["one.txt"]);
        Assert.NotNull(head.Tree["two.txt"]);
    }

    [Fact]
    public void No_changes_returns_null_and_leaves_head_at_base()
    {
        var sha = WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author);

        Assert.Null(sha);
        using var repo = new Repository(_workspace.Path);
        Assert.Equal(_workspace.BaseCommit, repo.Head.Tip.Sha);
    }

    [Fact]
    public void Commit_lands_on_the_agent_branch_after_the_agent_checked_out_another()
    {
        using (var repo = new Repository(_workspace.Path))
        {
            Commands.Checkout(repo, repo.CreateBranch("other"));
        }

        File.WriteAllText(FullPath("README.md"), "changed");

        var sha = WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author);

        using var check = new Repository(_workspace.Path);
        var branch = check.Branches["agent/t1"];
        Assert.Equal(sha, branch.Tip.Sha);
        Assert.Equal([_workspace.BaseCommit], branch.Tip.Parents.Select(p => p.Sha));
        Assert.Equal("changed", ((Blob)branch.Tip.Tree["README.md"].Target).GetContentText());
        Assert.Equal("refs/heads/agent/t1", check.Refs.Head.TargetIdentifier);
    }

    [Fact]
    public void Commit_rejects_core_worktree_in_the_workspace_config()
    {
        using var outside = new TempDir();
        File.WriteAllText(Path.Combine(outside.Path, "secrets.env"), "KEY=value");
        using (var repo = new Repository(_workspace.Path))
        {
            repo.Config.Set("core.worktree", outside.Path);
        }

        Assert.Throws<InvalidOperationException>(() => WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author));

        using var check = new Repository(_workspace.Path);
        Assert.Equal(_workspace.BaseCommit, check.Branches["agent/t1"].Tip.Sha);
    }

    [Fact]
    public void Ignored_files_are_not_committed()
    {
        File.WriteAllText(FullPath(".gitignore"), "bin/\n");
        using (var repo = new Repository(_workspace.Path))
        {
            Commands.Stage(repo, ".gitignore");
            repo.Commit("ignore bin", Author, Author);
        }

        Directory.CreateDirectory(FullPath("bin"));
        File.WriteAllText(FullPath("bin/x"), "build output");
        File.WriteAllText(FullPath("a.txt"), "kept");

        WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author);

        using var check = new Repository(_workspace.Path);
        var tree = check.Head.Tip.Tree;
        Assert.NotNull(tree["a.txt"]);
        Assert.Null(tree["bin/x"]);
    }

    [Fact]
    public void Merge_head_written_by_the_agent_adds_no_parent()
    {
        string forgedSha;
        using (var repo = new Repository(_workspace.Path))
        {
            File.WriteAllText(FullPath("forged.txt"), "forged");
            Commands.Stage(repo, "forged.txt");
            forgedSha = repo.Commit("forged", Author, Author).Sha;
            File.WriteAllText(Path.Combine(_workspace.Path, ".git", "MERGE_HEAD"), forgedSha + "\n");
        }

        File.WriteAllText(FullPath("README.md"), "changed");

        WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author);

        using var check = new Repository(_workspace.Path);
        Assert.Equal([_workspace.BaseCommit], check.Head.Tip.Parents.Select(p => p.Sha));
    }
}
