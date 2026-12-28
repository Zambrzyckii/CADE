using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Octokit;

namespace Cade.Adapters.GitHub.Items;

internal sealed class GitHubCommitChecks(GitHubClients clients)
{
    private const string CompletedRunWord = "completed";
    private const string PendingStateWord = "pending";

    private static readonly string[] PassingConclusionWords = ["success", "neutral", "skipped"];
    private static readonly string[] FailedStateWords = ["failure", "error"];

    public async Task<CommitChecksStatus> ChecksOfAsync(
        RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct)
    {
        var (response, combined) = await AnswersAsync(repository, commit, secrets, ct);
        var runs = response.CheckRuns ?? [];
        if (runs.Count < response.TotalCount)
        {
            throw new UnavailableException($"GitHub gave {runs.Count} of {response.TotalCount} check runs for {repository}.");
        }

        return StatusOf(runs, combined);
    }

    private async Task<(CheckRunsResponse Runs, CombinedCommitStatus Combined)> AnswersAsync(
        RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct)
    {
        try
        {
            var runs = await RunsAsync(repository, commit, secrets, ct);
            var combined = await CombinedStatusAsync(repository, commit, secrets, ct);

            return (runs, combined);
        }
        catch (EnvironmentException exception) when (exception is not TransientException)
        {
            throw new UnavailableException(exception.Message, exception);
        }
    }

    private Task<CheckRunsResponse> RunsAsync(RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct)
    {
        var readAll = () => clients.For(secrets).Check.Run
            .GetAllForReference(repository.Owner, repository.Name, commit.Value, new CheckRunRequest(), GitHubClients.Paging)
            .WaitAsync(ct);

        return GitHubCalls.Guard(readAll, repository.ToString(), ct);
    }

    private Task<CombinedCommitStatus> CombinedStatusAsync(
        RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct)
    {
        var read = () => clients.For(secrets).Repository.Status
            .GetCombined(repository.Owner, repository.Name, commit.Value)
            .WaitAsync(ct);

        return GitHubCalls.Guard(read, repository.ToString(), ct);
    }

    private static CommitChecksStatus StatusOf(IReadOnlyList<CheckRun> runs, CombinedCommitStatus combined)
    {
        var state = combined.State.StringValue;
        if (runs.Any(HasFailed) || FailedStateWords.Contains(state))
        {
            return CommitChecksStatus.Failed;
        }

        var isStatusPending = state == PendingStateWord && combined.TotalCount > 0;
        if (runs.Any(IsUnfinished) || isStatusPending)
        {
            return CommitChecksStatus.Running;
        }

        var hasNoCheck = runs.Count == 0 && combined.TotalCount == 0;

        return hasNoCheck ? CommitChecksStatus.None : CommitChecksStatus.Passed;
    }

    private static bool HasFailed(CheckRun run) =>
        !IsUnfinished(run) && !PassingConclusionWords.Contains(run.Conclusion?.StringValue);

    private static bool IsUnfinished(CheckRun run) => run.Status.StringValue != CompletedRunWord;
}
