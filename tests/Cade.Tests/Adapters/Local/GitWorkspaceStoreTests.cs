using System.Diagnostics;
using System.Runtime.Versioning;
using Cade.Adapters.Local.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local;

public sealed class GitWorkspaceStoreTests : IDisposable
{
    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly GitWorkspaceStore _store;

    public GitWorkspaceStoreTests()
    {
        _store = new GitWorkspaceStore(TestStorage.Under(_data.Path));
    }

    public void Dispose()
    {
        _data.Dispose();
        _source.Dispose();
    }

    private Task<Workspace> CreateWorkspace(RunId? run = null) =>
        _store.CreateAsync(TestStorage.RequestFor(_source.Path, run), CancellationToken.None);

    private static void AssertHidden(RetainedWorkspace retained)
    {
        Assert.Equal(GitMetadataState.Hidden, retained.GitMetadata);
        Assert.Null(retained.HideFailure);
    }

    [Fact]
    public async Task Workspace_starts_on_agent_branch_at_base_commit()
    {
        var ws = await CreateWorkspace();

        using var repo = new Repository(ws.Location.Value);
        using var sourceRepo = new Repository(_source.Path);
        var sourceSha = sourceRepo.Branches["main"].Tip.Sha;
        Assert.Equal("agent/t1", ws.Branch.Value);
        Assert.Equal("agent/t1", repo.Head.FriendlyName);
        Assert.Equal(sourceSha, repo.Head.Tip.Sha);
        Assert.Equal(sourceSha, ws.BaseCommit.Value);
        Assert.True(File.Exists(Path.Combine(ws.Location.Value, "README.md")));
    }

    [Fact]
    public async Task Cancelled_token_creates_no_workspace()
    {
        var layout = TestStorage.Under(_data.Path);
        var request = TestStorage.RequestFor(_source.Path);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.CreateAsync(request, cancellation.Token));

        Assert.False(Directory.Exists(layout.WorkspaceFor(request.Run)));
        Assert.False(Directory.Exists(layout.MirrorFor(request.Repository)));
    }

    [Fact]
    public async Task Workspace_has_no_alternates()
    {
        var ws = await CreateWorkspace();

        Assert.False(File.Exists(Path.Combine(ws.Location.Value, ".git", "objects", "info", "alternates")));
    }

    [Fact]
    public async Task Create_throws_when_the_run_directory_exists()
    {
        await CreateWorkspace();

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateWorkspace());
    }

    [Fact]
    public async Task Workspace_shares_no_object_files_with_the_mirror()
    {
        var ws = await CreateWorkspace();

        var start = new ProcessStartInfo("/usr/bin/find", [Path.Combine(ws.Location.Value, ".git", "objects"), "-type", "f", "-links", "+1"])
        {
            RedirectStandardOutput = true
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.Equal(0, process.ExitCode);
        Assert.Equal("", output);
    }

    [Fact]
    public async Task Workspace_has_no_origin_remote()
    {
        var ws = await CreateWorkspace();

        using var repo = new Repository(ws.Location.Value);
        Assert.Empty(repo.Network.Remotes);
    }

    [Fact]
    public async Task HideAgentGit_renames_a_git_directory()
    {
        var ws = await CreateWorkspace();

        var retained = _store.Retain(ws);

        AssertHidden(retained);
        Assert.False(Directory.Exists(Path.Combine(ws.Location.Value, ".git")));
        Assert.True(File.Exists(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName, "HEAD")));
    }

    [Fact]
    public async Task HideAgentGit_renames_a_git_file_without_reading_it()
    {
        var ws = await CreateWorkspace();
        var gitPath = Path.Combine(ws.Location.Value, ".git");
        Directory.Delete(gitPath, recursive: true);
        File.WriteAllText(gitPath, "gitdir: /nonexistent\n");

        var retained = _store.Retain(ws);

        AssertHidden(retained);
        Assert.False(File.Exists(gitPath));
        Assert.True(File.Exists(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName)));
    }

    [Fact]
    public async Task HideAgentGit_renames_a_symlink_without_following_it()
    {
        var ws = await CreateWorkspace();
        using var elsewhere = new TempDir();
        var gitPath = Path.Combine(ws.Location.Value, ".git");
        Directory.Delete(gitPath, recursive: true);
        Directory.CreateSymbolicLink(gitPath, elsewhere.Path);

        var retained = _store.Retain(ws);

        AssertHidden(retained);
        var hidden = new FileInfo(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName));
        Assert.Null(new FileInfo(gitPath).LinkTarget);
        Assert.Equal(elsewhere.Path, hidden.LinkTarget);
        Assert.True(Directory.Exists(elsewhere.Path));
    }

    [Fact]
    public async Task HideAgentGit_renames_a_dangling_symlink()
    {
        var ws = await CreateWorkspace();
        var gitPath = Path.Combine(ws.Location.Value, ".git");
        Directory.Delete(gitPath, recursive: true);
        File.CreateSymbolicLink(gitPath, "/nonexistent-cade-target");

        var retained = _store.Retain(ws);

        AssertHidden(retained);
        Assert.Null(new FileInfo(gitPath).LinkTarget);
        Assert.Equal("/nonexistent-cade-target", new FileInfo(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName)).LinkTarget);
    }

    [Fact]
    public async Task HideAgentGit_replaces_an_entry_the_agent_left_at_the_target_name()
    {
        var ws = await CreateWorkspace();
        var squatter = Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName);
        Directory.CreateDirectory(Path.Combine(squatter, "inner"));
        File.WriteAllText(Path.Combine(squatter, "inner", "file"), "x");

        var retained = _store.Retain(ws);

        AssertHidden(retained);
        Assert.False(Directory.Exists(Path.Combine(ws.Location.Value, ".git")));
        Assert.True(File.Exists(Path.Combine(squatter, "HEAD")));
        Assert.False(Directory.Exists(Path.Combine(squatter, "inner")));
    }

    [Fact]
    public async Task HideAgentGit_does_nothing_without_a_git_entry()
    {
        var ws = await CreateWorkspace();
        Directory.Delete(Path.Combine(ws.Location.Value, ".git"), recursive: true);

        var retained = _store.Retain(ws);

        AssertHidden(retained);
        Assert.False(Path.Exists(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName)));
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task HideAgentGit_works_when_the_agent_made_the_workspace_root_read_only()
    {
        var ws = await CreateWorkspace();
        const UnixFileMode readOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(ws.Location.Value, readOnly);
        try
        {
            var retained = _store.Retain(ws);

            AssertHidden(retained);
            Assert.False(Directory.Exists(Path.Combine(ws.Location.Value, ".git")));
            Assert.True(File.Exists(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName, "HEAD")));
        }
        finally
        {
            File.SetUnixFileMode(ws.Location.Value, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task HideAgentGit_replaces_a_squatter_that_contains_a_read_only_directory()
    {
        var ws = await CreateWorkspace();
        var squatter = Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName);
        var inner = Path.Combine(squatter, "inner", "deep");
        Directory.CreateDirectory(inner);
        File.WriteAllText(Path.Combine(inner, "file"), "x");
        const UnixFileMode readOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        File.SetUnixFileMode(inner, readOnly);
        File.SetUnixFileMode(Path.Combine(squatter, "inner"), readOnly);
        File.SetUnixFileMode(squatter, readOnly);
        try
        {
            var retained = _store.Retain(ws);

            AssertHidden(retained);
            Assert.False(Directory.Exists(Path.Combine(ws.Location.Value, ".git")));
            Assert.True(File.Exists(Path.Combine(squatter, "HEAD")));
            Assert.False(Directory.Exists(Path.Combine(squatter, "inner")));
        }
        finally
        {
            foreach (var path in new[] { inner, Path.Combine(squatter, "inner"), squatter }.Where(Directory.Exists))
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task HideAgentGit_works_when_the_agent_removed_all_access_to_the_workspace_root()
    {
        var ws = await CreateWorkspace();
        File.SetUnixFileMode(ws.Location.Value, UnixFileMode.None);
        try
        {
            var retained = _store.Retain(ws);

            AssertHidden(retained);
            Assert.False(Directory.Exists(Path.Combine(ws.Location.Value, ".git")));
            Assert.True(File.Exists(Path.Combine(ws.Location.Value, WorkspaceRetention.HiddenGitName, "HEAD")));
        }
        finally
        {
            File.SetUnixFileMode(ws.Location.Value, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task HasGitEntry_is_true_when_the_workspace_root_cannot_be_searched()
    {
        var ws = await CreateWorkspace();
        File.SetUnixFileMode(ws.Location.Value, UnixFileMode.None);
        try
        {
            Assert.True(WorkspaceRetention.HasGitEntry(ws.Location.Value));
        }
        finally
        {
            File.SetUnixFileMode(ws.Location.Value, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Retain_of_a_missing_directory_reports_Hidden()
    {
        var missing = Path.Combine(_data.Path, "workspaces", "never-created");
        var workspace = new Workspace(
            WorkspaceLocation.Parse(missing), AgentBranch.Parse("agent/t1"), CommitId.Parse(new string('a', 40)));

        var retained = _store.Retain(workspace);

        AssertHidden(retained);
        Assert.Equal(missing, retained.Location.Value);
        Assert.False(Path.Exists(missing));
    }

    [Fact]
    public async Task Discard_deletes_the_workspace_directory()
    {
        var ws = await CreateWorkspace();

        _store.Discard(ws);

        Assert.False(Directory.Exists(ws.Location.Value));
    }
}
