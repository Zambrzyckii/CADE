using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Application.Ports;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Cade.Tests.Support;
using Repository = LibGit2Sharp.Repository;

namespace Cade.Tests.Adapters.Local;

public sealed class CommitComparerTests : IDisposable
{
    private static readonly CommitAuthor Author = new("Owner", "owner@example.invalid");

    private static readonly DateTimeOffset When = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static readonly TaskTitle Title = TaskTitle.Parse("Do the task");

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly StorageLayout _layout;
    private readonly LibGit2WorkspaceGit _git;
    private readonly Workspace _workspace;

    public CommitComparerTests()
    {
        _source.Commit("b.txt", "to be deleted", "Add b");
        _source.Commit("c.txt", "one\ntwo\nthree\nfour\nfive\nsix\n", "Add c");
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

    private CommitId Commit() => _git.CommitChanges(_workspace, Title, Author, When)!;

    private CommitId CommitFile(string file, string content)
    {
        File.WriteAllText(FullPath(file), content);
        return Commit();
    }

    private ChangeSet CompareFromBase(CommitId to) => _git.Compare(_workspace, _workspace.BaseCommit, to);

    [Fact]
    public void Compare_lists_every_kind_of_change()
    {
        File.WriteAllText(FullPath("a.txt"), "added");
        File.WriteAllText(FullPath("README.md"), "changed");
        File.Delete(FullPath("b.txt"));
        File.Move(FullPath("c.txt"), FullPath("d.txt"));

        var changes = CompareFromBase(Commit());

        Assert.Equal(["README.md", "a.txt", "b.txt", "d.txt"], changes.Files.Select(f => f.Path));
        Assert.Equal(
            [ChangeKind.Modified, ChangeKind.Added, ChangeKind.Deleted, ChangeKind.Renamed],
            changes.Files.Select(f => f.Kind));
        Assert.Equal([null, null, null, "c.txt"], changes.Files.Select(f => f.Rename?.OldPath));
    }

    [Fact]
    public void Renamed_file_carries_its_old_path()
    {
        File.Move(FullPath("c.txt"), FullPath("d.txt"));
        File.AppendAllText(FullPath("d.txt"), "seven\n");

        var change = CompareFromBase(Commit()).Files.Single();

        Assert.Equal(ChangeKind.Renamed, change.Kind);
        Assert.Equal(new Rename("c.txt"), change.Rename);
        Assert.Equal(["seven"], change.AddedLines);
    }

    [Fact]
    public void Lines_are_the_added_and_removed_lines()
    {
        var first = CommitFile("a.txt", "one\ntwo\n");

        var change = _git.Compare(_workspace, first, CommitFile("a.txt", "one\nthree\n")).Files.Single();

        Assert.Equal(["three"], change.AddedLines);
        Assert.Equal(["two"], change.RemovedLines);
        Assert.False(change.IsBinary);
    }

    [Fact]
    public void Binary_file_has_no_lines()
    {
        File.WriteAllBytes(FullPath("image.bin"), [1, 0, 2, 0, 3]);

        var change = CompareFromBase(Commit()).Files.Single();

        Assert.True(change.IsBinary);
        Assert.Empty(change.AddedLines);
        Assert.Empty(change.RemovedLines);
    }

    [Fact]
    public void Compare_spans_several_commits()
    {
        CommitFile("a.txt", "first");
        var second = CommitFile("d.txt", "second");

        var changes = CompareFromBase(second);

        Assert.Equal(["a.txt", "d.txt"], changes.Files.Select(f => f.Path));
    }

    [Fact]
    public void Each_file_carries_its_own_patch()
    {
        File.WriteAllText(FullPath("a.txt"), "three\n");
        File.WriteAllText(FullPath("README.md"), "changed");

        var changes = CompareFromBase(Commit());

        var a = changes.Files.Single(f => f.Path == "a.txt").Patch;
        Assert.Contains("+three", a);
        Assert.DoesNotContain("changed", a);
        Assert.Contains("+changed", changes.Files.Single(f => f.Path == "README.md").Patch);
    }

    [Fact]
    public void Agent_config_does_not_change_the_comparison()
    {
        using (var agent = new Repository(_workspace.Location.Value))
        {
            agent.Config.Set("diff.renames", false);
        }

        File.Move(FullPath("c.txt"), FullPath("d.txt"));

        var change = CompareFromBase(Commit()).Files.Single();

        Assert.Equal(ChangeKind.Renamed, change.Kind);
        Assert.Equal("c.txt", change.Rename?.OldPath);
    }

    [Fact]
    public void Compare_throws_when_a_commit_is_missing()
    {
        var missing = CommitId.Parse(new string('a', 40));

        Assert.Throws<InvalidOperationException>(() => _git.Compare(_workspace, _workspace.BaseCommit, missing));
        Assert.Throws<InvalidOperationException>(() => _git.Compare(_workspace, missing, _workspace.BaseCommit));
    }

    [Fact]
    public void Read_file_gives_each_case_and_throws_for_a_missing_commit()
    {
        File.WriteAllText(FullPath("a.txt"), "zażółć\n");
        Directory.CreateDirectory(FullPath("dir"));
        File.WriteAllText(FullPath("dir/x.txt"), "x");
        File.WriteAllBytes(FullPath("image.bin"), [1, 0, 2]);
        var commit = Commit();

        Assert.Equal(new FileAtCommit.Text("zażółć\n"), _git.ReadFile(_workspace, commit, "a.txt"));
        Assert.Equal(new FileAtCommit.Text("initial"), _git.ReadFile(_workspace, _workspace.BaseCommit, "README.md"));
        Assert.IsType<FileAtCommit.Missing>(_git.ReadFile(_workspace, _workspace.BaseCommit, "a.txt"));
        Assert.IsType<FileAtCommit.Missing>(_git.ReadFile(_workspace, commit, "nothing.txt"));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "dir"));
        Assert.IsType<FileAtCommit.Binary>(_git.ReadFile(_workspace, commit, "image.bin"));
        Assert.Throws<InvalidOperationException>(
            () => _git.ReadFile(_workspace, CommitId.Parse(new string('a', 40)), "a.txt"));
    }

    [Fact]
    public void Read_file_gives_not_regular_for_a_changed_symbolic_link()
    {
        Directory.CreateDirectory(FullPath("tests"));
        File.CreateSymbolicLink(FullPath("tests/pending.txt"), "../README.md");
        var commit = Commit();

        Assert.Contains("tests/pending.txt", CompareFromBase(commit).Files.Select(file => file.Path));
        Assert.IsType<FileAtCommit.NotRegular>(_git.ReadFile(_workspace, commit, "tests/pending.txt"));
        Assert.Equal(new FileAtCommit.Text("initial"), _git.ReadFile(_workspace, commit, "README.md"));
    }
}
