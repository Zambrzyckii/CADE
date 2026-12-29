using System.Diagnostics;
using Cade.Adapters.Local.Harness;
using Cade.Application.Prompts;
using Cade.Domain.Errors;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class GitHarnessTests : IDisposable
{
    private readonly TempRepo _repo = TempRepo.Create();

    public GitHarnessTests()
    {
        _repo.Commit("harness/prompts/task.md", "prompt", "Add harness");
        _repo.Commit("harness/projects/sample/CLAUDE.md", "Sample.\n", "Add sample project");
        _repo.Commit(
            "harness/projects.json",
            """{ "projects": [ { "repository": "test/sample", "project": "sample" }, { "repository": "test/other", "project": "other" } ] }""",
            "Add router");
    }

    public void Dispose() => _repo.Dispose();

    private string HarnessPath => Path.Combine(_repo.Path, "harness");

    private GitHarness Harness => new(new HarnessLayout(HarnessPath, new ProjectRouter(HarnessPath)));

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

        Assert.Equal(RevParse("HEAD:harness"), version.HarnessTree.Sha.Value);
        Assert.Equal(RevParse("HEAD"), version.RepositoryTree.Sha.Value);
        Assert.Equal(WorkingTreeState.Clean, version.RepositoryTree.State);
        Assert.Equal(WorkingTreeState.Clean, version.HarnessTree.State);
    }

    [Fact]
    public void Harness_tree_is_unchanged_by_commits_outside_the_harness()
    {
        var before = Harness.ReadVersion();

        _repo.Commit("src/app.txt", "code", "Add code");
        var after = Harness.ReadVersion();

        Assert.Equal(before.HarnessTree.Sha, after.HarnessTree.Sha);
        Assert.NotEqual(before.RepositoryTree.Sha, after.RepositoryTree.Sha);
    }

    [Fact]
    public void Dirty_flags_follow_uncommitted_changes()
    {
        File.WriteAllText(Path.Combine(_repo.Path, "untracked.txt"), "x");
        var outside = Harness.ReadVersion();

        File.WriteAllText(Path.Combine(HarnessPath, "prompts", "task.md"), "changed");
        var inside = Harness.ReadVersion();

        Assert.Equal(WorkingTreeState.Dirty, outside.RepositoryTree.State);
        Assert.Equal(WorkingTreeState.Clean, outside.HarnessTree.State);
        Assert.Equal(WorkingTreeState.Dirty, inside.RepositoryTree.State);
        Assert.Equal(WorkingTreeState.Dirty, inside.HarnessTree.State);
    }

    [Fact]
    public void Template_is_read_for_each_run_kind()
    {
        _repo.Commit("harness/prompts/fix.md", "fix prompt", "Add fix prompt");
        _repo.Commit("harness/prompts/review.md", "review prompt", "Add review prompt");

        Assert.Equal("prompt", Harness.ReadPromptTemplate(PromptKind.Implement).Text);
        Assert.Equal("fix prompt", Harness.ReadPromptTemplate(PromptKind.Fix).Text);
        Assert.Equal("review prompt", Harness.ReadPromptTemplate(PromptKind.Review).Text);
    }

    [Fact]
    public void Missing_template_names_its_path()
    {
        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadPromptTemplate(PromptKind.Review));

        Assert.Equal($"Harness file '{Path.Combine(HarnessPath, "prompts", "review.md")}' does not exist.", error.Message);
    }

    [Fact]
    public void Missing_review_skill_names_its_path()
    {
        var error = Assert.Throws<InvalidInputException>(
            () => Harness.ReadSkill(RepositoryId.Parse("test/sample"), RunKind.Review));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "review-skill.md")}' does not exist.",
            error.Message);
    }
}
