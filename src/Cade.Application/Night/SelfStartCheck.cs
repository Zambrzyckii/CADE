using System.Globalization;
using Cade.Application.Policy;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories;

namespace Cade.Application.Night;

public sealed class SelfStartCheck(IDeliveryLedger ledger)
{
    public async Task<SelfStartResult> CheckAsync(RepositoryId repository, SelfStartGate gate, CancellationToken ct) =>
        gate switch
        {
            SelfStartGate.Open => new SelfStartResult(IsOpen: true, Total: 0, MergedAsIs: 0, SharePercent: null, Rule: "open"),
            SelfStartGate.Thresholds thresholds => await CountAsync(repository, thresholds, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(gate), gate, "Unknown self-start gate."),
        };

    private async Task<SelfStartResult> CountAsync(
        RepositoryId repository, SelfStartGate.Thresholds thresholds, CancellationToken ct)
    {
        var (pullRequests, percent) = thresholds;
        var (total, mergedAsIs) = await ledger.RecentMergeDecisionsAsync(repository, take: pullRequests, ct);
        int? share = total == 0 ? null : mergedAsIs * 100 / total;
        return new SelfStartResult(
            IsOpen: total >= pullRequests && share >= percent,
            Total: total,
            MergedAsIs: mergedAsIs,
            SharePercent: share,
            Rule: string.Create(CultureInfo.InvariantCulture, $"{pullRequests} pull requests, {percent} percent merged as is"));
    }
}
