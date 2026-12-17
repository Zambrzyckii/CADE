using System.Globalization;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record NewTask(
    TaskSource Source, string ExternalId, TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, int Priority)
{
    // The constructor checks that the id of an issue task names an issue and that its external id is the lowercase
    // repository, '#' and that issue number. Source, ExternalId, Spec and Repository have private init, so no copy made
    // outside the type can break that.
    public TaskSource Source { get; private init; } = Source;

    public string ExternalId { get; private init; } = Source == TaskSource.GitHubIssue
        ? CheckedIssueExternalId(ExternalId, Spec, Repository)
        : ExternalId;

    public TaskSpec Spec { get; private init; } = Spec;

    public RepositoryId Repository { get; private init; } = Repository;

    public int? IssueNumber => Source == TaskSource.GitHubIssue && IssueTaskIds.TryRead(Spec.Id, out _, out var number)
        ? number
        : null;

    public IReadOnlyList<string> Labels { get; init; } = [];

    public static NewTask ForIssue(
        RepositoryId repository, int number, TaskSpec spec, BranchName baseBranch, IReadOnlyList<string> labels) =>
        new(
            Source: TaskSource.GitHubIssue,
            ExternalId: IssueExternalId(repository, number),
            Spec: spec,
            Repository: repository,
            BaseBranch: baseBranch,
            Priority: 0)
        {
            Labels = labels,
        };

    private static string CheckedIssueExternalId(string externalId, TaskSpec spec, RepositoryId repository)
    {
        if (!IssueTaskIds.TryRead(spec.Id, out _, out var number))
        {
            throw new ArgumentException($"An issue task needs an issue task id, got '{spec.Id}'.", nameof(spec));
        }

        var expected = IssueExternalId(repository, number);
        if (externalId != expected)
        {
            throw new ArgumentException(
                $"Issue task {spec.Id} needs the external id '{expected}' of its repository and number, not '{externalId}'.",
                nameof(externalId));
        }

        return externalId;
    }

    private static string IssueExternalId(RepositoryId repository, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{repository.ToString().ToLowerInvariant()}#{number}");
}
