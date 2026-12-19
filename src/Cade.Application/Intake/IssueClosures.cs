using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

public sealed class IssueClosures(IRepositoryHost host, IIssueLedger issueLedger, ILogger<IssuePoller> logger)
{
    // Returns the tasks this call moved to closed. A task whose issue is in the list has an open issue, so only the other
    // tasks cost a request.
    public async Task<IReadOnlySet<TaskKey>> CloseAsync(
        RepositoryId repository, IReadOnlyList<IssueTask> tasks, IReadOnlyList<IssueSnapshot> listed, SecretSet loaded,
        CancellationToken ct)
    {
        var listedNumbers = listed.Select(issue => issue.Number).ToHashSet();
        var closed = new HashSet<TaskKey>();
        foreach (var task in tasks.Where(task => task.State != TaskState.Closed && !listedNumbers.Contains(task.Issue.Value)))
        {
            await IssueGuard.RunAsync(
                logger,
                repository,
                task.Issue.Value,
                loaded,
                async () =>
                {
                    var issue = await host.FindIssueAsync(repository, task.Issue, loaded, ct);
                    if ((issue is null || issue.State == IssueState.Closed)
                        && await issueLedger.CloseAsync(task.Key, ct) is TransitionResult.Applied)
                    {
                        closed.Add(task.Key);
                        Log.IssueTaskClosed(logger, task.Id.Value, task.Issue.Value, repository);
                    }
                },
                ct);
        }

        return closed;
    }
}
