using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

public sealed class FindingVerdicts(IRepositoryHost host, IIssueLedger issueLedger, ILogger<IssuePoller> logger)
{
    /// <summary>
    /// The owner accepts a filed issue with the label agent, which puts it in listed, and rejects it by closing it.
    /// listed must be read before this call, so an issue filed in between is missing and still open, which decides nothing.
    /// The catch around <see cref="RejectClosedAsync"/> lets the later jobs of the pass run after a failed list of proposals.
    /// </summary>
    public async Task WriteAsync(
        RepositoryId repository, IReadOnlyList<IssueSnapshot> listed, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var filed = await issueLedger.FiledIssuesAsync(repository, ct);
        var listedNumbers = listed.Select(issue => issue.Number).ToHashSet();
        foreach (var issue in filed.Where(issue => listedNumbers.Contains(issue.Issue.Value)))
        {
            await IssueGuard.RunAsync(
                logger, repository, issue.Issue.Value, loaded, () => AcceptAsync(repository, issue, ct), ct);
        }

        var unlisted = filed.Where(issue => !listedNumbers.Contains(issue.Issue.Value)).ToList();
        if (unlisted.Count == 0)
        {
            return;
        }

        try
        {
            await RejectClosedAsync(repository, unlisted, owner, loaded, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            Log.ProposedIssuesNotListed(logger, repository, loaded.Redact(exception.Message));
        }
    }

    /// <summary>
    /// One list covers every waiting proposal, so only an issue that is no open proposal any more costs a request.
    /// </summary>
    private async Task RejectClosedAsync(
        RepositoryId repository, IReadOnlyList<FiledIssue> unlisted, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var proposed = await host.ListOpenIssuesAsync(repository, AgentLabels.Proposed, owner, loaded, ct);
        var proposedNumbers = proposed.Select(issue => issue.Number).ToHashSet();
        foreach (var issue in unlisted.Where(issue => !proposedNumbers.Contains(issue.Issue.Value)))
        {
            await IssueGuard.RunAsync(
                logger,
                repository,
                issue.Issue.Value,
                loaded,
                async () =>
                {
                    var found = await host.FindIssueAsync(repository, issue.Issue, loaded, ct);
                    if ((found is null || found.State == IssueState.Closed)
                        && await issueLedger.RejectFindingAsync(issue.Finding, ct) == FindingDecisionResult.Decided)
                    {
                        Log.FilingRejected(logger, issue.Finding.Value, issue.Issue.Value, repository);
                    }
                },
                ct);
        }
    }

    private async Task AcceptAsync(RepositoryId repository, FiledIssue issue, CancellationToken ct)
    {
        if (await issueLedger.AcceptFindingAsync(issue.Finding, ct) == FindingDecisionResult.Decided)
        {
            Log.FilingAccepted(logger, issue.Finding.Value, issue.Issue.Value, repository);
        }
    }
}
