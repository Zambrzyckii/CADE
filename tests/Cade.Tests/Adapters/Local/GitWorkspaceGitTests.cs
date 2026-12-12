using Cade.Adapters.Local.WorkspaceGit;
using Cade.Application.Delivery;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local;

public sealed class GitWorkspaceGitTests : IDisposable
{
    private static readonly CommitAuthor Author = new("Owner", "owner@example.invalid");

    private static readonly DateTimeOffset When = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly Signature Identity = new(Author.Name, Author.Email, When);

    private static readonly TaskTitle Title = TaskTitle.Parse("Do the task");

    private static readonly IReadOnlyList<SecretNeedle> Needles = SecretScanPolicy.NeedlesFor(new SecretSet(
    [
        new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), "test-claude-token"),
        new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), "test-github-token"),
    ]));

    private readonly GitWorkspaceGit _git = new();
    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly Workspace _workspace;

    public GitWorkspaceGitTests()
    {
        _workspace = TestStorage.CreateWorkspace(_data.Path, _source.Path);
    }

    public void Dispose()
    {
        _data.Dispose();
        _source.Dispose();
    }

    private string FullPath(string file) => Path.Combine(_workspace.Location.Value, file);

    private CommitId? Commit(Workspace? workspace = null) =>
        _git.CommitChanges(workspace ?? _workspace, Title, Author, When);

    private CommitId CommitFile(string file, string content)
    {
        File.WriteAllText(FullPath(file), content);
        return Commit()!;
    }

    private static string RemoteBranchSha(string remotePath)
    {
        using var repo = new Repository(remotePath);
        return repo.Refs["refs/heads/agent/t1"].TargetIdentifier;
    }

    private static RemoteTarget Target(string path) => new(RemoteUrl.Parse(path), null);

    [Fact]
    public void All_changes_become_one_commit_by_the_given_author()
    {
        File.WriteAllText(FullPath("README.md"), "changed");
        File.WriteAllText(FullPath("new.txt"), "added");

        var commit = Commit();

        Assert.NotNull(commit);
        using var repo = new Repository(_workspace.Location.Value);
        var head = repo.Head.Tip;
        Assert.Equal(commit.Value, head.Sha);
        Assert.Equal([_workspace.BaseCommit.Value], head.Parents.Select(p => p.Sha));
        Assert.Equal("owner@example.invalid", head.Author.Email);
        Assert.Equal("owner@example.invalid", head.Committer.Email);
        Assert.Equal(When, head.Author.When);
        Assert.Equal("Do the task", head.Message.Trim());
        Assert.Equal("changed", ((Blob)head.Tree["README.md"].Target).GetContentText());
        Assert.Equal("added", ((Blob)head.Tree["new.txt"].Target).GetContentText());
    }

    [Fact]
    public void Agent_commits_are_folded_into_one_commit()
    {
        using (var repo = new Repository(_workspace.Location.Value))
        {
            File.WriteAllText(FullPath("one.txt"), "1");
            Commands.Stage(repo, "one.txt");
            repo.Commit("first", Identity, Identity);
            File.WriteAllText(FullPath("two.txt"), "2");
            Commands.Stage(repo, "two.txt");
            repo.Commit("second", Identity, Identity);
        }

        var commit = Commit();

        Assert.NotNull(commit);
        using var check = new Repository(_workspace.Location.Value);
        var head = check.Head.Tip;
        Assert.Equal([_workspace.BaseCommit.Value], head.Parents.Select(p => p.Sha));
        Assert.NotNull(head.Tree["one.txt"]);
        Assert.NotNull(head.Tree["two.txt"]);
    }

    [Fact]
    public void No_changes_returns_null_and_leaves_head_at_base()
    {
        var commit = Commit();

        Assert.Null(commit);
        using var repo = new Repository(_workspace.Location.Value);
        Assert.Equal(_workspace.BaseCommit.Value, repo.Head.Tip.Sha);
    }

    [Fact]
    public void Commit_lands_on_the_agent_branch_after_the_agent_checked_out_another()
    {
        using (var repo = new Repository(_workspace.Location.Value))
        {
            Commands.Checkout(repo, repo.CreateBranch("other"));
        }

        File.WriteAllText(FullPath("README.md"), "changed");

        var commit = Commit();

        using var check = new Repository(_workspace.Location.Value);
        var branch = check.Branches["agent/t1"];
        Assert.Equal(commit!.Value, branch.Tip.Sha);
        Assert.Equal([_workspace.BaseCommit.Value], branch.Tip.Parents.Select(p => p.Sha));
        Assert.Equal("changed", ((Blob)branch.Tip.Tree["README.md"].Target).GetContentText());
        Assert.Equal("refs/heads/agent/t1", check.Refs.Head.TargetIdentifier);
    }

    [Fact]
    public void Commit_rejects_core_worktree_in_the_workspace_config()
    {
        using var outside = new TempDir();
        File.WriteAllText(Path.Combine(outside.Path, "secrets.env"), "KEY=value");
        using (var repo = new Repository(_workspace.Location.Value))
        {
            repo.Config.Set("core.worktree", outside.Path);
        }

        Assert.Throws<UntrustedWorkspaceException>(() => Commit());

        using var check = new Repository(_workspace.Location.Value);
        Assert.Equal(_workspace.BaseCommit.Value, check.Branches["agent/t1"].Tip.Sha);
    }

    [Fact]
    public void Ignored_files_are_not_committed()
    {
        File.WriteAllText(FullPath(".gitignore"), "bin/\n");
        using (var repo = new Repository(_workspace.Location.Value))
        {
            Commands.Stage(repo, ".gitignore");
            repo.Commit("ignore bin", Identity, Identity);
        }

        Directory.CreateDirectory(FullPath("bin"));
        File.WriteAllText(FullPath("bin/x"), "build output");
        File.WriteAllText(FullPath("a.txt"), "kept");

        Commit();

        using var check = new Repository(_workspace.Location.Value);
        var tree = check.Head.Tip.Tree;
        Assert.NotNull(tree["a.txt"]);
        Assert.Null(tree["bin/x"]);
    }

    [Fact]
    public void Merge_head_written_by_the_agent_adds_no_parent()
    {
        string forgedSha;
        using (var repo = new Repository(_workspace.Location.Value))
        {
            File.WriteAllText(FullPath("forged.txt"), "forged");
            Commands.Stage(repo, "forged.txt");
            forgedSha = repo.Commit("forged", Identity, Identity).Sha;
            File.WriteAllText(Path.Combine(_workspace.Location.Value, ".git", "MERGE_HEAD"), forgedSha + "\n");
        }

        File.WriteAllText(FullPath("README.md"), "changed");

        Commit();

        using var check = new Repository(_workspace.Location.Value);
        Assert.Equal([_workspace.BaseCommit.Value], check.Head.Tip.Parents.Select(p => p.Sha));
    }

    [Fact]
    public void Token_value_in_a_new_file_is_found()
    {
        var commit = CommitFile("notes.txt", "token is test-claude-token ok");

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", _git.FindSecret(_workspace, commit, Needles)?.Label);
    }

    [Fact]
    public void Sk_ant_pattern_in_a_modified_file_is_found()
    {
        var commit = CommitFile("README.md", "initial sk-ant-abc");

        Assert.Equal("sk-ant- pattern", _git.FindSecret(_workspace, commit, Needles)?.Label);
    }

    [Fact]
    public void Token_value_in_a_file_name_is_found()
    {
        var commit = CommitFile("notes-test-github-token.txt", "clean content");

        Assert.Equal("CADE_GITHUB_TOKEN", _git.FindSecret(_workspace, commit, Needles)?.Label);
    }

    [Fact]
    public void Token_value_in_a_directory_name_is_found()
    {
        Directory.CreateDirectory(FullPath("test-claude-token"));
        var commit = CommitFile(Path.Combine("test-claude-token", "notes.txt"), "clean content");

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", _git.FindSecret(_workspace, commit, Needles)?.Label);
    }

    [Fact]
    public void Clean_commit_returns_null()
    {
        var commit = CommitFile("README.md", "changed");

        Assert.Null(_git.FindSecret(_workspace, commit, Needles));
    }

    [Fact]
    public void FindSecret_finds_a_token_in_the_old_path_of_a_renamed_file()
    {
        _source.Commit("notes-test-claude-token.txt", "content that stays the same across the rename", "Add notes");
        using var data = new TempDir();
        var workspace = TestStorage.CreateWorkspace(data.Path, _source.Path);
        using (var repo = new Repository(workspace.Location.Value))
        {
            repo.Config.Set("diff.renames", true);
        }

        var root = workspace.Location.Value;
        File.Move(Path.Combine(root, "notes-test-claude-token.txt"), Path.Combine(root, "notes.txt"));
        var commit = Commit(workspace)!;

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", _git.FindSecret(workspace, commit, Needles)?.Label);
    }

    [Fact]
    public async Task Agent_branch_is_force_pushed_to_a_local_bare_remote()
    {
        using var remote = TempRepo.Create(bare: true);
        File.WriteAllText(FullPath("a.txt"), "a");
        _git.CommitChanges(_workspace, TaskTitle.Parse("Add first file"), Author, When);

        await _git.PushBranchAsync(_workspace, Target(remote.Path), CancellationToken.None);

        string headSha;
        using (var repo = new Repository(_workspace.Location.Value))
        {
            headSha = repo.Head.Tip.Sha;
            Assert.Equal(headSha, RemoteBranchSha(remote.Path));
            repo.Commit("Amended", Identity, Identity, new CommitOptions { AmendPreviousCommit = true });
            Assert.NotEqual(headSha, repo.Head.Tip.Sha);
            headSha = repo.Head.Tip.Sha;
        }

        await _git.PushBranchAsync(_workspace, Target(remote.Path), CancellationToken.None);

        Assert.Equal(headSha, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Push_ignores_remote_redirects_in_the_workspace_config()
    {
        using var real = TempRepo.Create(bare: true);
        using var decoy = TempRepo.Create(bare: true);
        using (var repo = new Repository(_workspace.Location.Value))
        {
            repo.Config.Set($"url.{decoy.Path}.insteadOf", real.Path);
        }

        await _git.PushBranchAsync(_workspace, Target(real.Path), CancellationToken.None);

        Assert.Equal(_workspace.BaseCommit.Value, RemoteBranchSha(real.Path));
        using var decoyRepo = new Repository(decoy.Path);
        Assert.Empty(decoyRepo.Refs);
    }

    [Fact]
    public async Task Rejected_push_throws()
    {
        using var remote = TempRepo.Create(bare: true);
        var lockFile = Path.Combine(remote.Path, "refs", "heads", "agent", "t1.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");

        await Assert.ThrowsAsync<PushRejectedException>(
            () => _git.PushBranchAsync(_workspace, Target(remote.Path), CancellationToken.None));
    }

    [Fact]
    public async Task Cancelled_token_pushes_nothing()
    {
        using var remote = TempRepo.Create(bare: true);
        File.WriteAllText(FullPath("a.txt"), "a");
        _git.CommitChanges(_workspace, TaskTitle.Parse("Add first file"), Author, When);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _git.PushBranchAsync(_workspace, Target(remote.Path), cancellation.Token));

        using var remoteRepo = new Repository(remote.Path);
        Assert.Null(remoteRepo.Branches["agent/t1"]);
    }
}
