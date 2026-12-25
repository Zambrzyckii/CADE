using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Queue;

public sealed class NewTaskTests
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly BranchName Main = BranchName.Parse("main");

    private static TaskSpec SpecOf(TaskId id) => TaskSpec.Parse(id, TaskFile, id.Value);

    private static NewTask Constructed(string externalId, TaskSpec spec) => new(
        Source: TaskSource.GitHubIssue,
        ExternalId: externalId,
        Spec: spec,
        Repository: Repository,
        BaseBranch: Main,
        Priority: 0);

    [Fact]
    public void Issue_task_without_a_matching_id_is_rejected_at_construction()
    {
        var plain = SpecOf(TaskId.Parse("sample"));
        var issueFive = SpecOf(IssueTaskIds.For("sample", 5));

        Assert.Throws<ArgumentException>(() => NewTask.ForIssue(Repository, 5, plain, Main, []));
        Assert.Throws<ArgumentException>(() => NewTask.ForIssue(Repository, 6, issueFive, Main, []));
        Assert.Throws<ArgumentException>(() => Constructed("test/sample#6", issueFive));
        Assert.Throws<ArgumentException>(() => Constructed("test/other#5", issueFive));
    }

    [Fact]
    public void Issue_task_external_id_is_the_lowercase_repository_and_number()
    {
        var task = NewTask.ForIssue(RepositoryId.Parse("Test/Sample"), 5, SpecOf(IssueTaskIds.For("sample", 5)), Main, []);

        Assert.Equal("test/sample#5", task.ExternalId);
        Assert.Equal(5, task.IssueNumber);
    }
}
