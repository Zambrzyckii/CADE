using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local.WorkspaceGit;

public sealed class LibGit2WorkspaceGitTests : IDisposable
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

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly StorageLayout _layout;
    private readonly LibGit2WorkspaceGit _git;
    private readonly Workspace _workspace;

    public LibGit2WorkspaceGitTests()
    {
        _source.Commit("b.txt", "to be deleted", "Add b");
        _layout = TestStorage.Under(_data.Path);
        _git = new LibGit2WorkspaceGit(_layout);
        _workspace = TestStorage.CreateWorkspace(_data.Path, _source.Path);
    }

    public void Dispose()
    {
        _data.Dispose();
        _source.Dispose();
    }

    private string FullPath(string file) => Path.Combine(_workspace.Location.Value, file);

    private Repository OpenGitDirectory() => new(_layout.GitDirFor(_workspace.Location));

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

    private static IEnumerable<(string Path, Mode Mode)> Entries(Tree tree, string prefix = "")
    {
        foreach (var entry in tree)
        {
            var path = prefix + entry.Name;
            yield return (path, entry.Mode);
            if (entry.Target is Tree child)
            {
                foreach (var nested in Entries(child, path + "/"))
                {
                    yield return nested;
                }
            }
        }
    }

    [Fact]
    public void All_changes_become_one_commit_on_the_base()
    {
        File.WriteAllText(FullPath("README.md"), "changed");
        File.WriteAllText(FullPath("a.txt"), "added");
        File.Delete(FullPath("b.txt"));

        var commit = Commit();

        Assert.NotNull(commit);
        using var repo = OpenGitDirectory();
        var head = repo.Lookup<Commit>(commit.Value);
        Assert.Equal([_workspace.BaseCommit.Value], head.Parents.Select(p => p.Sha));
        Assert.Equal("owner@example.invalid", head.Author.Email);
        Assert.Equal("owner@example.invalid", head.Committer.Email);
        Assert.Equal(When, head.Author.When);
        Assert.Equal("Do the task", head.Message.Trim());
        Assert.Equal("changed", ((Blob)head.Tree["README.md"].Target).GetContentText());
        Assert.Equal("added", ((Blob)head.Tree["a.txt"].Target).GetContentText());
        Assert.Null(head.Tree["b.txt"]);
        Assert.Equal(commit.Value, repo.Refs["refs/heads/agent/t1"].TargetIdentifier);
    }

    [Fact]
    public void No_changes_returns_null()
    {
        Assert.Null(Commit());
    }

    [Fact]
    public void Ignored_files_are_not_committed()
    {
        File.WriteAllText(FullPath(".gitignore"), "bin/\n");
        Directory.CreateDirectory(FullPath("bin"));
        File.WriteAllText(FullPath("bin/x"), "build output");
        File.WriteAllText(FullPath("a.txt"), "kept");

        var commit = Commit();

        using var repo = OpenGitDirectory();
        var tree = repo.Lookup<Commit>(commit!.Value).Tree;
        Assert.NotNull(tree["a.txt"]);
        Assert.NotNull(tree[".gitignore"]);
        Assert.Null(tree["bin/x"]);
    }

    [Fact]
    public void Agent_git_directory_is_never_committed()
    {
        using (var agent = new Repository(_workspace.Location.Value))
        {
            agent.Config.Set("user.name", "Agent");
            Directory.CreateDirectory(Path.Combine(_workspace.Location.Value, ".git", "hooks"));
            File.WriteAllText(Path.Combine(_workspace.Location.Value, ".git", "hooks", "post-commit"), "#!/bin/sh\n");
            File.WriteAllText(FullPath("one.txt"), "1");
            Commands.Stage(agent, "one.txt");
            agent.Commit("first", Identity, Identity);
            File.WriteAllText(FullPath("two.txt"), "2");
            Commands.Stage(agent, "two.txt");
            agent.Commit("second", Identity, Identity);
        }

        var commit = Commit();

        using var repo = OpenGitDirectory();
        var made = repo.Lookup<Commit>(commit!.Value);
        Assert.Equal([_workspace.BaseCommit.Value], made.Parents.Select(p => p.Sha));
        Assert.NotNull(made.Tree["one.txt"]);
        Assert.NotNull(made.Tree["two.txt"]);
        Assert.DoesNotContain(
            Entries(made.Tree), entry => entry.Path.Split('/').Contains(".git", StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Agent_git_config_cannot_widen_the_commit()
    {
        using var outside = new TempDir();
        File.WriteAllText(Path.Combine(outside.Path, "secret.txt"), "KEY=value");
        using (var agent = new Repository(_workspace.Location.Value))
        {
            agent.Config.Set("core.worktree", outside.Path);
        }

        File.WriteAllText(FullPath("a.txt"), "a");

        var commit = Commit();

        using var repo = OpenGitDirectory();
        var tree = repo.Lookup<Commit>(commit!.Value).Tree;
        Assert.NotNull(tree["a.txt"]);
        Assert.DoesNotContain(Entries(tree), entry => entry.Path.EndsWith("secret.txt", StringComparison.Ordinal));
    }

    [Fact]
    public void Agent_merge_state_adds_no_parent()
    {
        string forgedSha;
        using (var agent = new Repository(_workspace.Location.Value))
        {
            File.WriteAllText(FullPath("forged.txt"), "forged");
            Commands.Stage(agent, "forged.txt");
            forgedSha = agent.Commit("forged", Identity, Identity).Sha;
            File.WriteAllText(Path.Combine(_workspace.Location.Value, ".git", "MERGE_HEAD"), forgedSha + "\n");
        }

        File.WriteAllText(FullPath("README.md"), "changed");

        var commit = Commit();

        using var repo = OpenGitDirectory();
        Assert.Equal([_workspace.BaseCommit.Value], repo.Lookup<Commit>(commit!.Value).Parents.Select(p => p.Sha));
    }

    [Fact]
    public void Nested_repository_is_left_out()
    {
        Directory.CreateDirectory(FullPath("sub"));
        Repository.Init(FullPath("sub"));
        File.WriteAllText(FullPath("sub/s.txt"), "inner");
        File.WriteAllText(FullPath("a.txt"), "a");

        var commit = Commit();

        using var repo = OpenGitDirectory();
        var tree = repo.Lookup<Commit>(commit!.Value).Tree;
        var entries = Entries(tree).ToList();
        Assert.NotNull(tree["a.txt"]);
        Assert.DoesNotContain(entries, entry => entry.Path == "sub" || entry.Path.StartsWith("sub/", StringComparison.Ordinal));
        Assert.DoesNotContain(entries, entry => entry.Mode == Mode.GitLink);
    }

    [Fact]
    public void Upper_case_dot_git_is_left_out()
    {
        Directory.CreateDirectory(FullPath(".GIT"));
        File.WriteAllText(FullPath(".GIT/x"), "x");
        File.WriteAllText(FullPath("a.txt"), "a");

        var commit = Commit();

        using var repo = OpenGitDirectory();
        var tree = repo.Lookup<Commit>(commit!.Value).Tree;
        Assert.NotNull(tree["a.txt"]);
        Assert.DoesNotContain(Entries(tree), entry => entry.Path.Split('/').Contains(".git", StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Secret_scan_reads_the_commit_from_the_git_directory()
    {
        using (var agent = new Repository(_workspace.Location.Value))
        {
            agent.Config.Set("core.worktree", Path.GetTempPath());
        }

        var commit = CommitFile("notes.txt", "token is test-claude-token ok");
        Directory.Delete(Path.Combine(_workspace.Location.Value, ".git"), recursive: true);

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", _git.FindSecret(_workspace, commit, Needles)?.Label);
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

        Assert.Equal("Anthropic key prefix", _git.FindSecret(_workspace, commit, Needles)?.Label);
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
        var run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 11, TimeSpan.Zero));
        var workspace = TestStorage.CreateWorkspace(_data.Path, _source.Path, run);

        var root = workspace.Location.Value;
        File.Move(Path.Combine(root, "notes-test-claude-token.txt"), Path.Combine(root, "notes.txt"));
        var commit = Commit(workspace)!;

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", _git.FindSecret(workspace, commit, Needles)?.Label);
    }

    [Fact]
    public async Task Push_sends_the_expected_commit()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");

        await _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, CancellationToken.None);

        Assert.Equal(commit.Value, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Push_refuses_a_branch_that_is_not_at_the_expected_commit()
    {
        using var remote = TempRepo.Create(bare: true);
        CommitFile("a.txt", "a");

        await Assert.ThrowsAsync<StateChangedException>(
            () => _git.PushBranchAsync(
                _workspace, _workspace.BaseCommit, Target(remote.Path), PushMode.Force, CancellationToken.None));

        using var remoteRepo = new Repository(remote.Path);
        Assert.Empty(remoteRepo.Refs);
    }

    [Fact]
    public async Task Push_twice_from_the_same_git_directory_succeeds()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");

        await _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, CancellationToken.None);
        await _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, CancellationToken.None);

        Assert.Equal(commit.Value, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Push_works_after_the_workspace_folder_is_deleted()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");
        new GitWorkspaceStore(_layout).DeleteWorkspace(_workspace);

        await _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, CancellationToken.None);

        Assert.False(Directory.Exists(_workspace.Location.Value));
        Assert.Equal(commit.Value, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Rejected_push_throws()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");
        var lockFile = Path.Combine(remote.Path, "refs", "heads", "agent", "t1.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");

        await Assert.ThrowsAsync<PushRejectedException>(
            () => _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, CancellationToken.None));
    }

    [Fact]
    public async Task Agent_git_config_does_not_redirect_the_push()
    {
        using var real = TempRepo.Create(bare: true);
        using var decoy = TempRepo.Create(bare: true);
        using (var agent = new Repository(_workspace.Location.Value))
        {
            agent.Config.Set($"url.{decoy.Path}.insteadOf", real.Path);
        }

        var commit = CommitFile("a.txt", "a");

        await _git.PushBranchAsync(_workspace, commit, Target(real.Path), PushMode.Force, CancellationToken.None);

        Assert.Equal(commit.Value, RemoteBranchSha(real.Path));
        using var decoyRepo = new Repository(decoy.Path);
        Assert.Empty(decoyRepo.Refs);
    }

    [Fact]
    public async Task Cancelled_token_pushes_nothing()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, cancellation.Token));

        using var remoteRepo = new Repository(remote.Path);
        Assert.Null(remoteRepo.Branches["agent/t1"]);
    }

    [Fact]
    public async Task Push_refuses_a_workspace_location_outside_the_workspaces()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");
        var outside = new Workspace(
            WorkspaceLocation.Parse(Path.Combine(_data.Path, "elsewhere", "x")), _workspace.Branch, _workspace.BaseCommit);

        await Assert.ThrowsAsync<UntrustedWorkspaceException>(
            () => _git.PushBranchAsync(outside, commit, Target(remote.Path), PushMode.Force, CancellationToken.None));
    }

    private static Commit AddCommit(Repository repo, string message, params Commit[] parents) =>
        repo.ObjectDatabase.CreateCommit(Identity, Identity, message, parents[0].Tree, parents, false);

    private string PushOwnerCommitToRemote(string remotePath)
    {
        var owner = _source.CommitToBranch("agent/t1", "owner.txt", "owner", "Owner work", from: _workspace.BaseCommit.Value);
        using var source = new Repository(_source.Path);
        source.Network.Push(source.Network.Remotes.Add("target", remotePath), "refs/heads/agent/t1:refs/heads/agent/t1");
        return owner;
    }

    [Fact]
    public void Merge_base_is_where_the_branch_left_the_base()
    {
        var commit = CommitFile("a.txt", "a");
        using (var repo = OpenGitDirectory())
        {
            var moved = AddCommit(repo, "Main moved on", repo.Lookup<Commit>(_workspace.BaseCommit.Value));
            repo.Refs.UpdateTarget(repo.Refs["refs/heads/main"], moved.Id);
        }

        Assert.Equal(_workspace.BaseCommit, _git.MergeBase(_workspace, BranchName.Parse("main")));
        Assert.NotEqual(commit, _git.MergeBase(_workspace, BranchName.Parse("main")));
    }

    [Fact]
    public void Merge_base_follows_a_merge_of_the_base_into_the_branch()
    {
        var commit = CommitFile("a.txt", "a");
        string moved;
        using (var repo = OpenGitDirectory())
        {
            var main = AddCommit(repo, "Main moved on", repo.Lookup<Commit>(_workspace.BaseCommit.Value));
            repo.Refs.UpdateTarget(repo.Refs["refs/heads/main"], main.Id);
            var merge = AddCommit(repo, "Merge main", repo.Lookup<Commit>(commit.Value), main);
            repo.Refs.UpdateTarget(repo.Refs["refs/heads/agent/t1"], merge.Id);
            moved = main.Sha;
        }

        Assert.Equal(moved, _git.MergeBase(_workspace, BranchName.Parse("main")).Value);
    }

    [Fact]
    public void Merge_base_of_unrelated_histories_is_refused()
    {
        CommitFile("a.txt", "a");
        using (var repo = OpenGitDirectory())
        {
            var orphan = repo.ObjectDatabase.CreateCommit(
                Identity, Identity, "Unrelated", repo.ObjectDatabase.CreateTree(new TreeDefinition()), [], false);
            repo.Refs.UpdateTarget(repo.Refs["refs/heads/main"], orphan.Id);
        }

        var error = Assert.Throws<StateChangedException>(() => _git.MergeBase(_workspace, BranchName.Parse("main")));

        Assert.Equal("The branch agent/t1 has no merge base with main.", error.Message);
    }

    [Fact]
    public void Ancestor_is_found_on_the_history_of_the_descendant()
    {
        var commit = CommitFile("a.txt", "a");

        Assert.True(_git.IsAncestor(_workspace, _workspace.BaseCommit, commit));
        Assert.True(_git.IsAncestor(_workspace, commit, commit));
        Assert.False(_git.IsAncestor(_workspace, commit, _workspace.BaseCommit));
    }

    [Fact]
    public async Task Fast_forward_push_moves_the_branch()
    {
        using var remote = TempRepo.Create(bare: true);
        _source.CreateBranch("agent/t1");
        using (var source = new Repository(_source.Path))
        {
            source.Network.Push(source.Network.Remotes.Add("target", remote.Path), "refs/heads/agent/t1:refs/heads/agent/t1");
        }

        var commit = CommitFile("c.txt", "c");

        await _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.FastForward, CancellationToken.None);

        Assert.Equal(commit.Value, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Fast_forward_push_refuses_to_overwrite_a_newer_remote_commit()
    {
        using var remote = TempRepo.Create(bare: true);
        var owner = PushOwnerCommitToRemote(remote.Path);
        var commit = CommitFile("a.txt", "a");

        var error = await Assert.ThrowsAsync<PushRejectedException>(
            () => _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.FastForward, CancellationToken.None));

        Assert.Equal($"agent/t1 is not a fast-forward of {owner}", error.Message);
        Assert.Equal(owner, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Push_that_is_not_a_fast_forward_is_refused_before_the_push()
    {
        using var remote = TempRepo.Create(bare: true);
        var pushed = CommitFile("a.txt", "a");
        await _git.PushBranchAsync(_workspace, pushed, Target(remote.Path), PushMode.Force, CancellationToken.None);
        CommitId sibling;
        using (var repo = OpenGitDirectory())
        {
            var commit = AddCommit(repo, "Sibling of the pushed commit", repo.Lookup<Commit>(_workspace.BaseCommit.Value));
            repo.Refs.UpdateTarget(repo.Refs["refs/heads/agent/t1"], commit.Id);
            sibling = CommitId.Parse(commit.Sha);
        }

        var error = await Assert.ThrowsAsync<PushRejectedException>(
            () => _git.PushBranchAsync(_workspace, sibling, Target(remote.Path), PushMode.FastForward, CancellationToken.None));

        Assert.Equal($"agent/t1 is not a fast-forward of {pushed.Value}", error.Message);
        Assert.Equal(pushed.Value, RemoteBranchSha(remote.Path));
        using var remoteRepo = new Repository(remote.Path);
        Assert.Null(remoteRepo.Lookup<Commit>(sibling.Value));
    }

    [Fact]
    public async Task Force_push_still_replaces_the_branch()
    {
        using var remote = TempRepo.Create(bare: true);
        PushOwnerCommitToRemote(remote.Path);
        var commit = CommitFile("a.txt", "a");

        await _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.Force, CancellationToken.None);

        Assert.Equal(commit.Value, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public async Task Fast_forward_push_keeps_the_remote_message_for_another_rejection()
    {
        using var remote = TempRepo.Create(bare: true);
        var commit = CommitFile("a.txt", "a");
        var lockFile = Path.Combine(remote.Path, "refs", "heads", "agent", "t1.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");

        var error = await Assert.ThrowsAsync<PushRejectedException>(
            () => _git.PushBranchAsync(_workspace, commit, Target(remote.Path), PushMode.FastForward, CancellationToken.None));

        Assert.StartsWith("The remote rejected the push (", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not a fast-forward", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Branch_name_with_fast_forward_in_it_does_not_mislabel_another_rejection()
    {
        using var remote = TempRepo.Create(bare: true);
        var run = RunId.For(TaskId.Parse("fast-forward-fix"), new DateTimeOffset(2026, 12, 10, 8, 9, 12, TimeSpan.Zero));
        var request = new Cade.Application.Workspaces.WorkspaceRequest(
            Run: run,
            Repository: RepositoryId.Parse("acme/widgets"),
            CloneUrl: RemoteUrl.Parse(_source.Path),
            BaseBranch: BranchName.Parse("main"),
            Branch: AgentBranch.Parse("agent/fast-forward-fix"),
            Origin: new Cade.Application.Workspaces.WorkspaceOrigin.FromBase());
        var workspace = await new GitWorkspaceStore(_layout).CreateAsync(request, CancellationToken.None);
        File.WriteAllText(Path.Combine(workspace.Location.Value, "a.txt"), "a");
        var commit = _git.CommitChanges(workspace, Title, Author, When)!;
        var lockFile = Path.Combine(remote.Path, "refs", "heads", "agent", "fast-forward-fix.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");

        var error = await Assert.ThrowsAsync<PushRejectedException>(
            () => _git.PushBranchAsync(workspace, commit, Target(remote.Path), PushMode.FastForward, CancellationToken.None));

        Assert.StartsWith("The remote rejected the push (", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_file_text()
    {
        Directory.CreateDirectory(FullPath("dir"));
        var commit = CommitFile("dir/a.txt", "zażółć\n");

        Assert.Equal(new FileAtCommit.Text("zażółć\n"), _git.ReadFile(_workspace, commit, "dir/a.txt"));
    }

    [Fact]
    public void Read_file_missing()
    {
        Directory.CreateDirectory(FullPath("dir"));
        var commit = CommitFile("dir/a.txt", "a");

        Assert.IsType<FileAtCommit.Missing>(_git.ReadFile(_workspace, commit, "nothing.txt"));
        Assert.IsType<FileAtCommit.Missing>(_git.ReadFile(_workspace, commit, "dir/nothing.txt"));
        Assert.IsType<FileAtCommit.Missing>(_git.ReadFile(_workspace, commit, "absent/nothing.txt"));
        Assert.IsType<FileAtCommit.Missing>(_git.ReadFile(_workspace, _workspace.BaseCommit, "dir/a.txt"));
    }

    [Fact]
    public void Read_file_not_regular()
    {
        Directory.CreateDirectory(FullPath("dir"));
        File.WriteAllText(FullPath("dir/a.txt"), "a");
        File.CreateSymbolicLink(FullPath("link"), "dir/a.txt");
        File.CreateSymbolicLink(FullPath("folder-link"), "dir");
        var commit = Commit()!;
        CommitId withSubmodule;
        using (var repo = OpenGitDirectory())
        {
            var parent = repo.Lookup<Commit>(commit.Value);
            var tree = TreeDefinition.From(parent.Tree).AddGitLink("sub", new ObjectId(new string('a', 40)));
            var added = repo.ObjectDatabase.CreateCommit(
                author: Identity,
                committer: Identity,
                message: "Add a submodule",
                tree: repo.ObjectDatabase.CreateTree(tree),
                parents: [parent],
                prettifyMessage: false);
            withSubmodule = CommitId.Parse(added.Sha);
        }

        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "dir"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "link"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, withSubmodule, "sub"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "dir/a.txt/inner.txt"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "link/inner.txt"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "folder-link/a.txt"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, withSubmodule, "sub/inner.txt"));
    }

    [Fact]
    public void Read_file_binary()
    {
        File.WriteAllBytes(FullPath("image.bin"), [1, 0, 2]);
        var commit = Commit()!;

        Assert.IsType<FileAtCommit.Binary>(_git.ReadFile(_workspace, commit, "image.bin"));
    }
}
