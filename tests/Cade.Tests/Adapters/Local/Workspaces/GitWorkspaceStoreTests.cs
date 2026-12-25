using System.Diagnostics;
using System.Formats.Tar;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local.Workspaces;

public sealed class GitWorkspaceStoreTests : IDisposable
{
    private static readonly CommitAuthor Author = new("Owner", "owner@example.invalid");

    private static readonly DateTimeOffset When = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly RunId NextRun = RunId.For(
        TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 11, TimeSpan.Zero));

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly StorageLayout _layout;
    private readonly GitWorkspaceStore _store;

    public GitWorkspaceStoreTests()
    {
        _layout = TestStorage.Under(_data.Path);
        _store = new GitWorkspaceStore(_layout);
    }

    public void Dispose()
    {
        _data.Dispose();
        _source.Dispose();
    }

    private Task<Workspace> CreateWorkspace(RunId? run = null) =>
        _store.CreateAsync(TestStorage.RequestFor(_source.Path, run), CancellationToken.None);

    private CommitId CommitFile(Workspace workspace, string file, string content)
    {
        File.WriteAllText(Path.Combine(workspace.Location.Value, file), content);
        return new LibGit2WorkspaceGit(_layout).CommitChanges(workspace, TaskTitle.Parse("Do the task"), Author, When)!;
    }

    private Task<Workspace> Continue(Workspace source, CommitId commit) =>
        _store.CreateAsync(
            TestStorage.RequestFor(_source.Path, NextRun, new WorkspaceOrigin.FromWorkspace(source, commit)),
            CancellationToken.None);

    private static List<TarEntry> ReadArchive(string archive)
    {
        using var stream = File.OpenRead(archive);
        using var reader = new TarReader(stream);
        var entries = new List<TarEntry>();
        while (reader.GetNextEntry() is { } entry)
        {
            entries.Add(entry);
        }

        return entries;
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
    public async Task Clone_deletes_the_folder_on_a_failed_check()
    {
        _source.CreateBranch("agent/t1");
        var request = TestStorage.RequestFor(_source.Path) with { BaseBranch = BranchName.Parse("agent/t1") };

        await Assert.ThrowsAsync<NameConflictException>(() => _store.CreateAsync(request, CancellationToken.None));

        Assert.False(Directory.Exists(_layout.WorkspaceFor(request.Run)));
    }

    [Fact]
    public async Task Workspace_shares_no_object_files_with_the_mirror()
    {
        var ws = await CreateWorkspace();

        var start = new ProcessStartInfo(
            "/usr/bin/find", [Path.Combine(ws.Location.Value, ".git", "objects"), "-type", "f", "-links", "+1"])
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
    public async Task Create_makes_an_orchestrator_git_directory_outside_the_workspace()
    {
        var ws = await CreateWorkspace();

        var gitDirectory = Path.Combine(_data.Path, "gitdirs", $"{TestStorage.DefaultRun.Value}.git");
        Assert.Equal(gitDirectory, _layout.GitDirFor(ws.Location));
        Assert.True(Repository.IsValid(gitDirectory));
        Assert.DoesNotContain(ws.Location.Value, gitDirectory, StringComparison.Ordinal);
        using var repo = new Repository(gitDirectory);
        Assert.True(repo.Info.IsBare);
        Assert.NotNull(repo.Lookup<Commit>(ws.BaseCommit.Value));
    }

    [Fact]
    public async Task Retain_archives_the_workspace_and_removes_the_folder()
    {
        var ws = await CreateWorkspace();

        var archiveResult = _store.Archive(ws);

        var archive = Path.Combine(_data.Path, "kept", $"{TestStorage.DefaultRun.Value}.tar");
        var archived = Assert.IsType<ArchiveResult.Archived>(archiveResult);
        Assert.Equal(archive, archived.Archive);
        Assert.Equal(ws.Location, archiveResult.Workspace);
        Assert.False(Directory.Exists(ws.Location.Value));
        var names = ReadArchive(archive).Select(entry => entry.Name).ToList();
        Assert.Contains("README.md", names);
        Assert.Contains(".git/HEAD", names);
    }

    [Fact]
    public async Task Archive_stores_symlinks_without_following_them()
    {
        var ws = await CreateWorkspace();
        File.CreateSymbolicLink(Path.Combine(ws.Location.Value, "l"), "/etc/hostname");

        var archiveResult = _store.Archive(ws);

        var archived = Assert.IsType<ArchiveResult.Archived>(archiveResult);
        var link = Assert.Single(ReadArchive(archived.Archive), entry => entry.Name == "l");
        Assert.Equal(TarEntryType.SymbolicLink, link.EntryType);
        Assert.Equal("/etc/hostname", link.LinkName);
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task Archive_works_after_the_agent_removed_permissions()
    {
        var ws = await CreateWorkspace();
        var locked = Path.Combine(ws.Location.Value, "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(locked, "inner.txt"), "x");
        File.WriteAllText(Path.Combine(ws.Location.Value, "private.txt"), "y");
        File.SetUnixFileMode(Path.Combine(ws.Location.Value, "private.txt"), UnixFileMode.None);
        File.SetUnixFileMode(locked, UnixFileMode.None);

        var archiveResult = _store.Archive(ws);

        var archived = Assert.IsType<ArchiveResult.Archived>(archiveResult);
        Assert.False(Directory.Exists(ws.Location.Value));
        var names = ReadArchive(archived.Archive).Select(entry => entry.Name).ToList();
        Assert.Contains("locked/inner.txt", names);
        Assert.Contains("private.txt", names);
    }

    [Fact]
    public async Task Archive_leaves_out_a_unix_socket_and_still_removes_the_folder()
    {
        var ws = await CreateWorkspace();
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(Path.Combine(ws.Location.Value, "s.sock")));

        var archiveResult = _store.Archive(ws);

        var archived = Assert.IsType<ArchiveResult.Archived>(archiveResult);
        Assert.False(Directory.Exists(ws.Location.Value));
        var names = ReadArchive(archived.Archive).Select(entry => entry.Name).ToList();
        Assert.Contains("README.md", names);
        Assert.DoesNotContain("s.sock", names);
    }

    [Fact]
    public async Task Unstorable_entry_is_skipped()
    {
        var ws = await CreateWorkspace();
        var nested = Path.Combine(ws.Location.Value, "nested");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "notes.txt"), "x");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(Path.Combine(nested, "agent.sock")));
        new PaxTarEntry(TarEntryType.Fifo, "pipe").ExtractToFile(Path.Combine(nested, "pipe"), overwrite: false);
        var expected = Directory.EnumerateFileSystemEntries(ws.Location.Value, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(ws.Location.Value, path))
            .Where(name => name != "nested/agent.sock")
            .Order(StringComparer.Ordinal)
            .ToList();

        var archiveResult = _store.Archive(ws);

        var archived = Assert.IsType<ArchiveResult.Archived>(archiveResult);
        var entries = ReadArchive(archived.Archive);
        Assert.Equal(expected, entries.Select(entry => entry.Name).Order(StringComparer.Ordinal));
        Assert.Equal(TarEntryType.Fifo, Assert.Single(entries, entry => entry.Name == "nested/pipe").EntryType);
    }

    [Fact]
    public async Task Archive_that_fails_in_the_middle_of_an_entry_reports_a_failure_and_keeps_the_folder()
    {
        var ws = await CreateWorkspace();
        File.WriteAllBytes(Path.Combine(ws.Location.Value, "big.bin"), new byte[1024 * 1024]);

        var archiveResult = WorkspaceArchiver.Archive(_layout, ws.Location, stream => new FailingStream(stream, 64 * 1024));

        var notArchived = Assert.IsType<ArchiveResult.NotArchived>(archiveResult);
        Assert.Contains("No space left on device", notArchived.Failure);
        Assert.True(Directory.Exists(ws.Location.Value));
        Assert.False(File.Exists(Path.Combine(_layout.Archives, $"{TestStorage.DefaultRun.Value}.tar")));
    }

    [Fact]
    public void Retain_of_a_missing_folder_reports_a_failure()
    {
        var missing = new Workspace(
            WorkspaceLocation.Parse(Path.Combine(_data.Path, "workspaces", "never-created")),
            AgentBranch.Parse("agent/t1"),
            CommitId.Parse(new string('a', 40)));

        var archiveResult = _store.Archive(missing);

        var notArchived = Assert.IsType<ArchiveResult.NotArchived>(archiveResult);
        Assert.NotNull(notArchived.Failure);
    }

    [Fact]
    public async Task Archive_result_is_archived_or_not_archived()
    {
        var ws = await CreateWorkspace();

        var first = _store.Archive(ws);
        var second = _store.Archive(ws);

        var archived = Assert.IsType<ArchiveResult.Archived>(first);
        Assert.Equal(ws.Location, archived.Workspace);
        Assert.Equal(Path.Combine(_data.Path, "kept", $"{TestStorage.DefaultRun.Value}.tar"), archived.Archive);
        var notArchived = Assert.IsType<ArchiveResult.NotArchived>(second);
        Assert.Equal(ws.Location, notArchived.Workspace);
        Assert.Contains("does not exist", notArchived.Failure);
    }

    [Fact]
    public async Task Release_removes_only_the_git_directory()
    {
        var ws = await CreateWorkspace();

        _store.DeleteGitDirectory(ws);
        _store.DeleteGitDirectory(ws);

        Assert.False(Directory.Exists(_layout.GitDirFor(ws.Location)));
        Assert.True(Directory.Exists(ws.Location.Value));
    }

    [Fact]
    public async Task Discard_keeps_the_git_directory()
    {
        var ws = await CreateWorkspace();

        _store.DeleteWorkspace(ws);

        Assert.False(Directory.Exists(ws.Location.Value));
        Assert.True(Directory.Exists(_layout.GitDirFor(ws.Location)));
    }

    [Fact]
    public void Sweep_archives_every_workspace_and_keeps_named_git_directories()
    {
        foreach (var name in new[] { "r1", "r2" })
        {
            Directory.CreateDirectory(Path.Combine(_layout.Workspaces, name));
            File.WriteAllText(Path.Combine(_layout.Workspaces, name, "file.txt"), name);
        }

        foreach (var name in new[] { "r1.git", "r2.git", "r3.git" })
        {
            Directory.CreateDirectory(Path.Combine(_layout.GitDirs, name));
        }

        var keep = WorkspaceLocation.Parse(Path.Combine(_layout.Workspaces, "r2"));

        var report = _store.Sweep([keep]);

        Assert.Equal(2, report.WorkspacesArchived);
        Assert.Equal(2, report.GitDirectoriesRemoved);
        Assert.Empty(report.Failures);
        Assert.True(File.Exists(Path.Combine(_layout.Archives, "r1.tar")));
        Assert.True(File.Exists(Path.Combine(_layout.Archives, "r2.tar")));
        Assert.Empty(Directory.GetDirectories(_layout.Workspaces));
        Assert.Equal([Path.Combine(_layout.GitDirs, "r2.git")], Directory.GetDirectories(_layout.GitDirs));
    }

    [Fact]
    public void Sweep_archives_the_good_folder_and_names_the_one_that_cannot_be_archived()
    {
        foreach (var name in new[] { "bad", "good" })
        {
            Directory.CreateDirectory(Path.Combine(_layout.Workspaces, name));
            File.WriteAllText(Path.Combine(_layout.Workspaces, name, "file.txt"), name);
        }

        Directory.CreateDirectory(Path.Combine(_layout.Archives, "bad.tar.partial"));

        var report = _store.Sweep([]);

        Assert.Equal(1, report.WorkspacesArchived);
        Assert.True(File.Exists(Path.Combine(_layout.Archives, "good.tar")));
        Assert.True(Directory.Exists(Path.Combine(_layout.Workspaces, "bad")));
        Assert.False(Directory.Exists(Path.Combine(_layout.Workspaces, "good")));
        var failure = Assert.Single(report.Failures);
        Assert.StartsWith(Path.Combine(_layout.Workspaces, "bad") + ": ", failure, StringComparison.Ordinal);
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void Sweep_goes_on_after_a_git_directory_that_cannot_be_deleted()
    {
        var stuck = Path.Combine(_layout.GitDirs, "r1.git", "inner");
        Directory.CreateDirectory(Path.Combine(stuck, "deep"));
        Directory.CreateDirectory(Path.Combine(_layout.GitDirs, "r2.git"));
        File.SetUnixFileMode(stuck, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var report = _store.Sweep([]);

            Assert.Equal(1, report.GitDirectoriesRemoved);
            Assert.False(Directory.Exists(Path.Combine(_layout.GitDirs, "r2.git")));
            var failure = Assert.Single(report.Failures);
            Assert.StartsWith(Path.Combine(_layout.GitDirs, "r1.git") + ": ", failure, StringComparison.Ordinal);
        }
        finally
        {
            File.SetUnixFileMode(stuck, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Sweep_of_an_empty_data_root_reports_nothing()
    {
        var report = _store.Sweep([]);

        Assert.Equal(0, report.WorkspacesArchived);
        Assert.Equal(0, report.GitDirectoriesRemoved);
        Assert.Empty(report.Failures);
    }

    [Fact]
    public void Git_directory_of_a_location_outside_the_workspaces_is_refused()
    {
        var outside = new Workspace(
            WorkspaceLocation.Parse(Path.Combine(_data.Path, "elsewhere", "r1")),
            AgentBranch.Parse("agent/t1"),
            CommitId.Parse(new string('a', 40)));

        Assert.Throws<UntrustedWorkspaceException>(() => _store.DeleteGitDirectory(outside));
        Assert.Throws<UntrustedWorkspaceException>(() => _layout.GitDirFor(outside.Location));
    }

    [Fact]
    public async Task Discard_deletes_the_workspace_directory()
    {
        var ws = await CreateWorkspace();

        _store.DeleteWorkspace(ws);

        Assert.False(Directory.Exists(ws.Location.Value));
    }

    [Fact]
    public async Task Checkout_holds_the_commit_and_no_uncommitted_file()
    {
        var ws = await CreateWorkspace();
        var commit = CommitFile(ws, "a.txt", "committed");
        File.WriteAllText(Path.Combine(ws.Location.Value, "u.txt"), "uncommitted");

        var checkout = await _store.CheckOutAsync(ws, commit, NextRun, CancellationToken.None);

        Assert.Equal(_layout.WorkspaceFor(NextRun), checkout.Location.Value);
        Assert.Equal(commit, checkout.BaseCommit);
        Assert.Equal("committed", File.ReadAllText(Path.Combine(checkout.Location.Value, "a.txt")));
        Assert.False(File.Exists(Path.Combine(checkout.Location.Value, "u.txt")));
        using var repo = new Repository(checkout.Location.Value);
        Assert.Equal(commit.Value, repo.Head.Tip.Sha);
        Assert.Empty(repo.Network.Remotes);
        Assert.False(Directory.Exists(_layout.GitDirFor(checkout.Location)));
    }

    [Fact]
    public async Task Checkout_of_a_commit_that_is_not_the_branch_tip_is_refused()
    {
        var ws = await CreateWorkspace();
        var first = CommitFile(ws, "a.txt", "one");
        CommitFile(ws, "b.txt", "two");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _store.CheckOutAsync(ws, first, NextRun, CancellationToken.None));

        Assert.False(Directory.Exists(_layout.WorkspaceFor(NextRun)));
    }

    [Fact]
    public async Task Discard_removes_a_checkout()
    {
        var ws = await CreateWorkspace();
        var commit = CommitFile(ws, "a.txt", "committed");
        var checkout = await _store.CheckOutAsync(ws, commit, NextRun, CancellationToken.None);

        _store.DeleteWorkspace(checkout);

        Assert.False(Directory.Exists(checkout.Location.Value));
        Assert.True(Directory.Exists(_layout.GitDirFor(ws.Location)));
    }

    [Fact]
    public async Task Continued_workspace_starts_at_the_earlier_commit()
    {
        var earlier = await CreateWorkspace();
        var commit = CommitFile(earlier, "a.txt", "committed");
        File.WriteAllText(Path.Combine(earlier.Location.Value, "u.txt"), "uncommitted");

        var continued = await Continue(earlier, commit);

        Assert.Equal(commit, continued.BaseCommit);
        Assert.Equal(earlier.Branch, continued.Branch);
        Assert.Equal(_layout.WorkspaceFor(NextRun), continued.Location.Value);
        Assert.Equal("committed", File.ReadAllText(Path.Combine(continued.Location.Value, "a.txt")));
        Assert.False(File.Exists(Path.Combine(continued.Location.Value, "u.txt")));
        using var repo = new Repository(continued.Location.Value);
        Assert.Equal("agent/t1", repo.Head.FriendlyName);
        Assert.Equal(commit.Value, repo.Head.Tip.Sha);
        Assert.Empty(repo.Network.Remotes);
        using var gitDirectory = new Repository(_layout.GitDirFor(continued.Location));
        Assert.NotNull(gitDirectory.Lookup<Commit>(commit.Value));
        Assert.NotNull(gitDirectory.Lookup<Commit>(earlier.BaseCommit.Value));
    }

    [Fact]
    public async Task Commit_in_a_continued_workspace_has_the_earlier_commit_as_parent()
    {
        var earlier = await CreateWorkspace();
        var commit = CommitFile(earlier, "a.txt", "one");
        var continued = await Continue(earlier, commit);

        var next = CommitFile(continued, "b.txt", "two");

        using var gitDirectory = new Repository(_layout.GitDirFor(continued.Location));
        var parent = Assert.Single(gitDirectory.Lookup<Commit>(next.Value).Parents);
        Assert.Equal(commit.Value, parent.Sha);
    }

    [Fact]
    public async Task Push_of_a_continued_workspace_carries_both_commits()
    {
        using var remote = TempRepo.Create(bare: true);
        var earlier = await CreateWorkspace();
        var commit = CommitFile(earlier, "a.txt", "one");
        var continued = await Continue(earlier, commit);
        var next = CommitFile(continued, "b.txt", "two");

        await new LibGit2WorkspaceGit(_layout).PushBranchAsync(
            continued, next, new RemoteTarget(RemoteUrl.Parse(remote.Path), null), PushMode.Force, CancellationToken.None);

        using var repo = new Repository(remote.Path);
        Assert.Equal(next.Value, repo.Refs["refs/heads/agent/t1"].TargetIdentifier);
        var pushed = repo.Lookup<Commit>(next.Value);
        var parent = Assert.Single(pushed.Parents);
        Assert.Equal(commit.Value, parent.Sha);
        Assert.Equal(earlier.BaseCommit.Value, Assert.Single(parent.Parents).Sha);
    }

    [Fact]
    public async Task Continued_workspace_needs_only_the_earlier_git_directory()
    {
        var earlier = await CreateWorkspace();
        var commit = CommitFile(earlier, "a.txt", "committed");
        _store.DeleteWorkspace(earlier);

        var continued = await Continue(earlier, commit);

        Assert.Equal("committed", File.ReadAllText(Path.Combine(continued.Location.Value, "a.txt")));
    }

    private Task<Workspace> StartAtPullRequest(string lastPushed, RunId? run = null) =>
        _store.CreateAsync(
            TestStorage.RequestFor(_source.Path, run, new WorkspaceOrigin.FromBranch(CommitId.Parse(lastPushed))),
            CancellationToken.None);

    [Fact]
    public async Task Pull_request_start_begins_at_the_branch_tip()
    {
        var pushed = _source.CommitToBranch("agent/t1", "a.txt", "agent work", "Agent work");

        var workspace = await StartAtPullRequest(pushed);

        Assert.Equal(pushed, workspace.BaseCommit.Value);
        Assert.Equal("agent/t1", workspace.Branch.Value);
        Assert.Equal("agent work", File.ReadAllText(Path.Combine(workspace.Location.Value, "a.txt")));
        using var repo = new Repository(workspace.Location.Value);
        Assert.Equal("agent/t1", repo.Head.FriendlyName);
        Assert.Equal(pushed, repo.Head.Tip.Sha);
        Assert.Empty(repo.Network.Remotes);
        using var gitDirectory = new Repository(_layout.GitDirFor(workspace.Location));
        Assert.Equal(pushed, gitDirectory.Branches["agent/t1"].Tip.Sha);
        Assert.NotNull(gitDirectory.Branches["main"]);
    }

    [Fact]
    public async Task Owner_commits_on_the_branch_are_kept()
    {
        var pushed = _source.CommitToBranch("agent/t1", "a.txt", "agent work", "Agent work");
        var owner = _source.CommitToBranch("agent/t1", "owner.txt", "owner work", "Owner work");

        var workspace = await StartAtPullRequest(pushed);

        Assert.Equal(owner, workspace.BaseCommit.Value);
        Assert.Equal("owner work", File.ReadAllText(Path.Combine(workspace.Location.Value, "owner.txt")));
        Assert.Equal("agent work", File.ReadAllText(Path.Combine(workspace.Location.Value, "a.txt")));
        var next = CommitFile(workspace, "c.txt", "continued");
        using var gitDirectory = new Repository(_layout.GitDirFor(workspace.Location));
        Assert.Equal(owner, Assert.Single(gitDirectory.Lookup<Commit>(next.Value).Parents).Sha);
        Assert.NotNull(gitDirectory.Lookup<Commit>(pushed));
    }

    [Fact]
    public async Task Branch_without_the_last_pushed_commit_is_refused()
    {
        var pushed = _source.CommitToBranch("agent/t1", "a.txt", "agent work", "Agent work");
        await StartAtPullRequest(pushed);
        _source.CommitToBranch("agent/t1", "c.txt", "rewritten", "Rewritten branch", from: _source.BranchTip("main"));

        var error = await Assert.ThrowsAsync<StateChangedException>(() => StartAtPullRequest(pushed, NextRun));

        Assert.Equal($"The branch agent/t1 no longer holds the last pushed commit {pushed}.", error.Message);
        Assert.False(Directory.Exists(_layout.WorkspaceFor(NextRun)));
        Assert.False(Directory.Exists(_layout.GitDirFor(WorkspaceLocation.Parse(_layout.WorkspaceFor(NextRun)))));
    }

    [Fact]
    public async Task Last_pushed_commit_unknown_to_the_mirror_is_refused()
    {
        _source.CommitToBranch("agent/t1", "a.txt", "agent work", "Agent work");

        var error = await Assert.ThrowsAsync<StateChangedException>(() => StartAtPullRequest(new string('a', 40)));

        Assert.Equal($"The branch agent/t1 no longer holds the last pushed commit {new string('a', 40)}.", error.Message);
        Assert.False(Directory.Exists(_layout.WorkspaceFor(TestStorage.DefaultRun)));
    }

    [Fact]
    public async Task Missing_branch_is_refused()
    {
        var error = await Assert.ThrowsAsync<StateChangedException>(() => StartAtPullRequest(new string('a', 40)));

        Assert.Equal("The branch agent/t1 does not exist on the remote.", error.Message);
        Assert.False(Directory.Exists(_layout.WorkspaceFor(TestStorage.DefaultRun)));
    }

    [Fact]
    public async Task Workspace_from_base()
    {
        _source.CommitToBranch("agent/t1", "a.txt", "agent work", "Agent work");

        var workspace = await _store.CreateAsync(
            TestStorage.RequestFor(_source.Path, origin: new WorkspaceOrigin.FromBase()), CancellationToken.None);

        var main = _source.BranchTip("main");
        Assert.Equal(main, workspace.BaseCommit.Value);
        Assert.False(File.Exists(Path.Combine(workspace.Location.Value, "a.txt")));
        using var gitDirectory = new Repository(_layout.GitDirFor(workspace.Location));
        Assert.Equal(main, gitDirectory.Branches["main"].Tip.Sha);
        Assert.Null(gitDirectory.Branches["agent/t1"]);
    }

    [Fact]
    public async Task Workspace_from_an_earlier_workspace()
    {
        var earlier = await CreateWorkspace();
        var commit = CommitFile(earlier, "a.txt", "earlier work");

        var workspace = await _store.CreateAsync(
            TestStorage.RequestFor(_source.Path, NextRun, new WorkspaceOrigin.FromWorkspace(earlier, commit)),
            CancellationToken.None);

        Assert.Equal(commit, workspace.BaseCommit);
        Assert.Equal("earlier work", File.ReadAllText(Path.Combine(workspace.Location.Value, "a.txt")));
        using var gitDirectory = new Repository(_layout.GitDirFor(workspace.Location));
        Assert.Equal(commit.Value, gitDirectory.Branches["agent/t1"].Tip.Sha);
        Assert.Equal(earlier.BaseCommit.Value, gitDirectory.Branches["main"].Tip.Sha);
    }

    [Fact]
    public async Task Workspace_from_the_pull_request_branch()
    {
        var pushed = _source.CommitToBranch("agent/t1", "a.txt", "agent work", "Agent work");

        var workspace = await _store.CreateAsync(
            TestStorage.RequestFor(_source.Path, origin: new WorkspaceOrigin.FromBranch(CommitId.Parse(pushed))),
            CancellationToken.None);

        Assert.Equal(pushed, workspace.BaseCommit.Value);
        Assert.Equal("agent work", File.ReadAllText(Path.Combine(workspace.Location.Value, "a.txt")));
        using var gitDirectory = new Repository(_layout.GitDirFor(workspace.Location));
        Assert.Equal(pushed, gitDirectory.Branches["agent/t1"].Tip.Sha);
        Assert.Equal(_source.BranchTip("main"), gitDirectory.Branches["main"].Tip.Sha);
    }

    private sealed class FailingStream(Stream inner, int limit) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (inner.Position + buffer.Length > limit)
            {
                throw new IOException("No space left on device");
            }

            inner.Write(buffer);
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
