using System.Diagnostics;
using Apss.Worker.Git;

namespace Apss.Tests.Git;

public sealed class HarnessSnapshotTests : IDisposable
{
    private readonly TempRepo _repo = TempRepo.Create();

    public HarnessSnapshotTests()
    {
        _repo.Commit("harness/prompts/task.md", "prompt", "Add harness");
    }

    public void Dispose() => _repo.Dispose();

    private string HarnessPath => Path.Combine(_repo.Path, "harness");

    private string RevParse(string revision)
    {
        var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, WorkingDirectory = _repo.Path };
        start.ArgumentList.Add("rev-parse");
        start.ArgumentList.Add(revision);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    [Fact]
    public void Harness_tree_matches_the_folder_tree_at_HEAD()
    {
        var snapshot = HarnessSnapshot.Take(HarnessPath);

        Assert.Equal(RevParse("HEAD:harness"), snapshot.HarnessTree);
        Assert.Equal(RevParse("HEAD"), snapshot.RepoCommit);
        Assert.False(snapshot.RepoDirty);
        Assert.False(snapshot.HarnessDirty);
    }

    [Fact]
    public void Harness_tree_is_unchanged_by_commits_outside_the_harness()
    {
        var before = HarnessSnapshot.Take(HarnessPath);

        _repo.Commit("src/app.txt", "code", "Add code");
        var after = HarnessSnapshot.Take(HarnessPath);

        Assert.Equal(before.HarnessTree, after.HarnessTree);
        Assert.NotEqual(before.RepoCommit, after.RepoCommit);
    }

    [Fact]
    public void Dirty_flags_follow_uncommitted_changes()
    {
        File.WriteAllText(Path.Combine(_repo.Path, "untracked.txt"), "x");
        var outside = HarnessSnapshot.Take(HarnessPath);

        File.WriteAllText(Path.Combine(HarnessPath, "prompts", "task.md"), "changed");
        var inside = HarnessSnapshot.Take(HarnessPath);

        Assert.True(outside.RepoDirty);
        Assert.False(outside.HarnessDirty);
        Assert.True(inside.RepoDirty);
        Assert.True(inside.HarnessDirty);
    }
}
