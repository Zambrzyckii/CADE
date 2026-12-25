using Cade.Application.Panel;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api;

internal sealed record TaskRefDto(long Key, string Id, string Title, string Repository, int? Issue, string? IssueUrl)
{
    public static TaskRefDto For(TaskRow task) => Of(task.Key, task.Id, task.Title, task.Repository, task.Issue);

    public static TaskRefDto For(ActiveTaskRow task) => Of(task.Key, task.Id, task.Title, task.Repository, task.Issue);

    /// <summary>Null for the run of a job, which has no task.</summary>
    public static TaskRefDto? For(RunRow run) =>
        run is { Task: { } key, TaskId: { } id, TaskTitle: { } title, Repository: { } repository }
            ? Of(key, id, title, repository, run.Issue)
            : null;

    private static TaskRefDto Of(TaskKey key, TaskId id, string title, RepositoryId repository, IssueNumber? issue) => new(
        Key: key.Value,
        Id: id.Value,
        Title: title,
        Repository: repository.Value,
        Issue: issue?.Value,
        IssueUrl: GitHubLinks.IssueOf(repository, issue));
}
