using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.RepositoryCopy;

public sealed class RepositoryCopier(
    IOptions<IntakeOptions> options,
    IItemHost items,
    IRepositoryHost host,
    IRepositoryCopyStore store,
    ISecretStore secrets,
    TimeProvider time,
    ILogger<RepositoryCopier> logger)
{
    public async Task<CopyReport> CopyOnceAsync(CancellationToken ct)
    {
        var loaded = secrets.Read();
        var owner = await host.IdentityAsync(loaded, ct);
        var repositories = options.Value.Repositories;
        await store.RemoveUnwatchedAsync([.. repositories.Select(configured => RepositoryId.Parse(configured.Repository))], ct);

        var report = new CopyReport(Repositories: 0, Items: 0, ChecksRead: 0, Failed: 0);
        foreach (var configured in repositories)
        {
            var watched = new WatchedRepository(RepositoryId.Parse(configured.Repository), configured.BaseBranch, owner);
            var now = time.GetUtcNow();
            try
            {
                var recorded = await ReadAsync(watched, now, loaded, ct);
                report = report with { Items = report.Items + recorded };

                foreach (var due in await store.ListChecksDueAsync(watched.Repository, now, ct))
                {
                    var answered = await ReadChecksAsync(due, now, loaded, ct);
                    report = report with { ChecksRead = report.ChecksRead + (answered ? 1 : 0) };
                }

                report = report with { Repositories = report.Repositories + 1 };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                var failure = loaded.Redact(exception.Message);
                Log.RepositoryCopyFailed(logger, watched.Repository.Value, failure);
                await store.RecordFailureAsync(watched, failure, now, ct);
                report = report with { Failed = report.Failed + 1 };
            }
        }

        return report;
    }

    private async Task<int> ReadAsync(WatchedRepository watched, DateTimeOffset now, SecretSet loaded, CancellationToken ct)
    {
        var state = await store.FindStateAsync(watched.Repository, ct);
        if (state is { ReadAt: { } readAt, FullReadAt: { } fullReadAt } && now - fullReadAt < CopyIntervals.FullEvery)
        {
            return await ReadChangesAsync(watched, readAt - CopyIntervals.Overlap, now, loaded, ct);
        }

        return await ReadInFullAsync(watched, now, loaded, ct);
    }

    private async Task<int> ReadChangesAsync(
        WatchedRepository watched, DateTimeOffset since, DateTimeOffset now, SecretSet loaded, CancellationToken ct)
    {
        var changed = await items.ListChangedItemsAsync(watched.Repository, since, loaded, ct);
        var pullRequests = await items.ListOpenPullRequestsAsync(watched.Repository, loaded, ct);

        var kept = LastOfEachNumber([.. changed, .. pullRequests]);
        await store.RecordReadingAsync(new RepositoryReading(watched, now, kept), ct);
        return kept.Count;
    }

    private async Task<int> ReadInFullAsync(
        WatchedRepository watched, DateTimeOffset now, SecretSet loaded, CancellationToken ct)
    {
        var open = await items.ListOpenItemsAsync(watched.Repository, loaded, ct);
        var changed = await items.ListChangedItemsAsync(watched.Repository, now - CopyIntervals.ClosedFor, loaded, ct);
        var pullRequests = await items.ListOpenPullRequestsAsync(watched.Repository, loaded, ct);
        var labels = await items.ListLabelsAsync(watched.Repository, loaded, ct);

        var listed = LastOfEachNumber([.. open, .. changed, .. pullRequests]);
        var kept = listed.Where(item => IsOpenOrClosedRecently(item, now)).ToList();
        await store.RecordFullReadingAsync(new RepositoryReading(watched, now, kept), labels, ct);
        return kept.Count;
    }

    private static List<RepositoryItemSnapshot> LastOfEachNumber(IEnumerable<RepositoryItemSnapshot> listed) =>
        [.. listed.GroupBy(item => item.Number).Select(sameNumber => sameNumber.Last())];

    private static bool IsOpenOrClosedRecently(RepositoryItemSnapshot item, DateTimeOffset now)
    {
        if (item.State == RepositoryItemState.Open)
        {
            return true;
        }

        return now - (item.ClosedAt ?? item.ChangedAt) <= CopyIntervals.ClosedFor;
    }

    private async Task<bool> ReadChecksAsync(ChecksDue due, DateTimeOffset now, SecretSet loaded, CancellationToken ct)
    {
        CommitChecksStatus? status = null;
        try
        {
            status = await items.ChecksOfAsync(due.Item.Repository, due.Head, loaded, ct);
        }
        catch (UnavailableException exception)
        {
            var reason = loaded.Redact(exception.Message);
            Log.ChecksNotRead(logger, due.Item.Repository.Value, due.Item.Number.Value, reason);
        }

        await store.RecordChecksAsync(due.Item, due.Head, status, now, ct);
        return status is not null;
    }
}
