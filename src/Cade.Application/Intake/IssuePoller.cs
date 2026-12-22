using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Intake;

public sealed class IssuePoller(
    IOptions<IntakeOptions> options,
    IRepositoryHost host,
    IIssueLedger issueLedger,
    ISecretStore secrets,
    IssueIngest issueIngest,
    IssueClosures issueClosures,
    FindingVerdicts findingVerdicts,
    FailureReports failureReports,
    LabelRepairs labelRepairs,
    OwnerCommands ownerCommands,
    ILogger<IssuePoller> logger)
{
    private HostUser? _loggedOwner;

    // One pass over every configured repository, in configuration order. A repository that fails is logged with its
    // redacted message and the pass goes on, so the report sums the repositories that finished.
    public async Task<IntakeReport> PollOnceAsync(CancellationToken ct)
    {
        var repositories = options.Value.Repositories;
        var total = new IntakeReport(0, 0, 0, 0);
        if (repositories.Count == 0)
        {
            return total;
        }

        var loaded = secrets.Read();
        var owner = await OwnerAsync(loaded, ct);
        foreach (var configured in repositories)
        {
            try
            {
                total = total.Plus(await PollRepositoryAsync(configured, owner, loaded, ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.IntakeRepositoryFailed(logger, configured.Repository, loaded.Redact(exception.Message));
            }
        }

        return total;
    }

    // The host caches the identity per token. The log names it on the first pass and again only when it changes.
    private async Task<HostUser> OwnerAsync(SecretSet loaded, CancellationToken ct)
    {
        var user = await host.IdentityAsync(loaded, ct);
        if (user != _loggedOwner)
        {
            Log.IntakeActsFor(logger, user.Login, user.Id);
            _loggedOwner = user;
        }

        return user;
    }

    // The list is read before the tasks, which the label repairs rely on. The commands come last and skip the tasks that the
    // closures closed in this pass, so a closing remark on a closed issue gets no reply.
    private async Task<IntakeReport> PollRepositoryAsync(
        IntakeRepository configured, HostUser owner, SecretSet loaded, CancellationToken ct)
    {
        var repository = RepositoryId.Parse(configured.Repository);
        var baseBranch = BranchName.Parse(configured.BaseBranch);
        var listed = await host.ListOpenIssuesAsync(repository, AgentLabels.Start, owner, loaded, ct);
        var tasks = await issueLedger.IssueTasksAsync(repository, ct);
        var ingested = await issueIngest.IngestAsync(repository, baseBranch, listed, tasks, owner, loaded, ct);
        var closed = await issueClosures.CloseAsync(repository, tasks, listed, loaded, ct);
        await findingVerdicts.WriteAsync(repository, listed, owner, loaded, ct);
        await failureReports.WriteAsync(repository, tasks, loaded, ct);
        await labelRepairs.WriteAsync(repository, tasks, listed, loaded, ct);
        await ownerCommands.ApplyAsync(repository, tasks.Where(task => !closed.Contains(task.Key)).ToList(), owner, loaded, ct);
        return new IntakeReport(
            Issues: ingested.Issues, Enqueued: ingested.Enqueued, NotReady: ingested.NotReady, Closed: closed.Count);
    }
}
