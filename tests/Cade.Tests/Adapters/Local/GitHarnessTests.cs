using System.Diagnostics;
using Cade.Adapters.Local.Harness;
using Cade.Domain.Errors;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;

namespace Cade.Tests.Adapters.Local;

public sealed class GitHarnessTests : IDisposable
{
    private readonly TempRepo _repo = TempRepo.Create();

    public GitHarnessTests()
    {
        _repo.Commit("harness/prompts/task.md", "prompt", "Add harness");
        _repo.Commit("harness/projects/sample/CLAUDE.md", "Sample.\n", "Add sample project");
    }

    public void Dispose() => _repo.Dispose();

    private string HarnessPath => Path.Combine(_repo.Path, "harness");

    private GitHarness Harness => new(new HarnessLayout(HarnessPath));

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
        var version = Harness.ReadVersion();

        Assert.Equal(RevParse("HEAD:harness"), version.Harness.Sha);
        Assert.Equal(RevParse("HEAD"), version.Repository.Sha);
        Assert.Equal(WorkingTreeState.Clean, version.Repository.State);
        Assert.Equal(WorkingTreeState.Clean, version.Harness.State);
    }

    [Fact]
    public void Harness_tree_is_unchanged_by_commits_outside_the_harness()
    {
        var before = Harness.ReadVersion();

        _repo.Commit("src/app.txt", "code", "Add code");
        var after = Harness.ReadVersion();

        Assert.Equal(before.Harness.Sha, after.Harness.Sha);
        Assert.NotEqual(before.Repository.Sha, after.Repository.Sha);
    }

    [Fact]
    public void Dirty_flags_follow_uncommitted_changes()
    {
        File.WriteAllText(Path.Combine(_repo.Path, "untracked.txt"), "x");
        var outside = Harness.ReadVersion();

        File.WriteAllText(Path.Combine(HarnessPath, "prompts", "task.md"), "changed");
        var inside = Harness.ReadVersion();

        Assert.Equal(WorkingTreeState.Dirty, outside.Repository.State);
        Assert.Equal(WorkingTreeState.Clean, outside.Harness.State);
        Assert.Equal(WorkingTreeState.Dirty, inside.Repository.State);
        Assert.Equal(WorkingTreeState.Dirty, inside.Harness.State);
    }

    [Fact]
    public void Missing_project_instructions_name_the_path()
    {
        var error = Assert.Throws<InvalidInputException>(
            () => Harness.ReadProjectInstructions(RepositoryId.Parse("test/other")));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "other", "CLAUDE.md")}' does not exist.", error.Message);
    }

    [Fact]
    public void Project_folder_is_the_lowercased_repository_name()
    {
        var instructions = Harness.ReadProjectInstructions(RepositoryId.Parse("test/Sample"));

        Assert.Equal("Sample.\n", instructions.Text);
    }
}
